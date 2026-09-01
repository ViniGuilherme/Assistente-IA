using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using NAudio.Wave;
using FutebolAssistenteIA.Config;

namespace FutebolAssistenteIA.Services;

public sealed class ServicoEntradaVoz : IDisposable
{
    private readonly ConfiguradorApp _configuracao;
    private readonly HttpClient _clienteHttp;
    private readonly Channel<string> _enunciados;

    private readonly object _sincronizacao = new();
    private WaveInEvent? _entradaOnda;
    private MemoryStream _bufferPCM;

    private CancellationTokenSource? _tokenCancelamento;
    private bool _iniciado;
    private bool _vozAtiva;
    private bool _finalizando;
    private DateTime _inicioEnunciadoUtc;
    private DateTime _ultimaVozUtc;
    private DateTime _ultimoDebugUtc = DateTime.MinValue;

    public ServicoEntradaVoz(ConfiguradorApp configuracao)
    {
        _configuracao = configuracao;
        _clienteHttp = new HttpClient();
        _clienteHttp.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _configuracao.ChaveAPIOpenAI);

        _enunciados = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        _bufferPCM = new MemoryStream();
    }

    public Task IniciarAsync(CancellationToken tokenCancelamento)
    {
        if (_iniciado) return Task.CompletedTask;

        ApagarEnunciadosPendentes();
        ResetarEstadoEnunciado();

        _tokenCancelamento = CancellationTokenSource.CreateLinkedTokenSource(tokenCancelamento);

        var formatoOnda = new WaveFormat(_configuracao.TaxaAmostragemFala, 16, 1);
        _entradaOnda = new WaveInEvent
        {
            WaveFormat = formatoOnda,
            BufferMilliseconds = 50 // mais responsivo pra detectar silêncio
        };

        _entradaOnda.DataAvailable += AoDadosDisponiveis;
        _entradaOnda.RecordingStopped += AoParadaGravacao;

        try
        {
            _entradaOnda.StartRecording();
            Console.WriteLine("STT: ouvindo microfone (Whisper).");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"STT: falha ao iniciar gravação do microfone: {ex.Message}");
            throw;
        }
        _iniciado = true;
        return Task.CompletedTask;
    }

    public Task PararAsync()
    {
        if (!_iniciado) return Task.CompletedTask;
        _iniciado = false;

        try { _tokenCancelamento?.Cancel(); } catch { /* ignore */ }

        var entradaOnda = _entradaOnda;
        _entradaOnda = null;

        if (entradaOnda != null)
        {
            try { entradaOnda.DataAvailable -= AoDadosDisponiveis; } catch { /* ignore */ }
            try { entradaOnda.RecordingStopped -= AoParadaGravacao; } catch { /* ignore */ }
            try { entradaOnda.StopRecording(); } catch { /* ignore */ }
            try { entradaOnda.Dispose(); } catch { /* ignore */ }
        }

        _tokenCancelamento?.Dispose();
        _tokenCancelamento = null;

        lock (_sincronizacao)
        {
            _bufferPCM.Dispose();
            _bufferPCM = new MemoryStream();
        }

        ResetarEstadoEnunciado();
        ApagarEnunciadosPendentes();
        return Task.CompletedTask;
    }

    public Task<string> AguardarProximoEnunciadoAsync(CancellationToken tokenCancelamento)
    {
        return _enunciados.Reader.ReadAsync(tokenCancelamento).AsTask();
    }

    private void AoParadaGravacao(object? sender, StoppedEventArgs e)
    {
        _ = sender;
        _ = e;
    }

    private void ResetarEstadoEnunciado()
    {
        lock (_sincronizacao)
        {
            _bufferPCM.SetLength(0);
        }

        _vozAtiva = false;
        _finalizando = false;
    }

    private void AoDadosDisponiveis(object? sender, WaveInEventArgs e)
    {
        try
        {
            if (!_iniciado) return;
            if (_tokenCancelamento?.IsCancellationRequested == true) return;

            // Calcula "energia" aproximada via amplitude máxima.
            int abMaximo = 0;
            for (int i = 0; i < e.BytesRecorded; i += 2)
            {
                short amostra = BitConverter.ToInt16(e.Buffer, i);
                int absoluto = Math.Abs(amostra);
                if (absoluto > abMaximo) abMaximo = absoluto;
            }

            bool ehVoz = abMaximo >= _configuracao.LimiarAmplitudeVoz;
            var agora = DateTime.UtcNow;

            byte[]? capturaPCM = null;

            lock (_sincronizacao)
            {
                // Log leve 1x/s para sabermos se o sistema está "ouvindo" e se o threshold está sendo atingido.
                if ((agora - _ultimoDebugUtc).TotalMilliseconds >= 1000)
                {
                    _ultimoDebugUtc = agora;
                    Console.WriteLine($"STT debug: abMaximo={abMaximo} vozAtiva={_vozAtiva}");
                }

                if (ehVoz)
                {
                    if (!_vozAtiva)
                    {
                        _vozAtiva = true;
                        _inicioEnunciadoUtc = agora;
                        _ultimaVozUtc = agora;
                        _bufferPCM.SetLength(0);
                        Console.WriteLine("STT: voz detectada, gravando até parar.");
                    }

                    _ultimaVozUtc = agora;
                    _bufferPCM.Write(e.Buffer, 0, e.BytesRecorded);
                    return;
                }

                if (!_vozAtiva)
                {
                    return; // ainda está no silêncio inicial
                }

                // Ainda "dentro" da fala: bufferiza tudo até encerrar por silêncio.
                _bufferPCM.Write(e.Buffer, 0, e.BytesRecorded);

                var milissegundosEnunciado = (agora - _inicioEnunciadoUtc).TotalMilliseconds;
                var milissegundosSilencio = (agora - _ultimaVozUtc).TotalMilliseconds;

                if (!_finalizando &&
                    milissegundosEnunciado >= _configuracao.DuracaoMinimaFalaMs &&
                    milissegundosSilencio >= _configuracao.DuracaoSilencioTerminoMs)
                {
                    _finalizando = true;
                    capturaPCM = _bufferPCM.ToArray();

                    _vozAtiva = false;
                    _bufferPCM.SetLength(0);
                    Console.WriteLine("STT: fim de fala detectado. Enviando ao Whisper...");
                }
            }

            if (capturaPCM != null)
            {
                try { _entradaOnda?.StopRecording(); } catch { /* ignore */ }
                _ = Task.Run(async () => await TranscrevaEEmitaAsync(capturaPCM).ConfigureAwait(false));
            }
        }
        catch
        {
            // Evita que erros no handler matem o processo.
        }
    }

    private async Task TranscrevaEEmitaAsync(byte[] capturaPCM)
    {
        try
        {
            if (_tokenCancelamento?.IsCancellationRequested == true) return;

            var bytesWav = ConstruaWavAPartirDePcm16BitMono(capturaPCM, _configuracao.TaxaAmostragemFala);
            var texto = await TranscrevaWavAsync(bytesWav, _tokenCancelamento?.Token ?? CancellationToken.None).ConfigureAwait(false);
            texto = texto?.Trim() ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(texto) && texto.Length >= 2)
            {
                Console.WriteLine($"STT: Whisper retornou: {texto}");
                _enunciados.Writer.TryWrite(texto);
            }
            else
            {
                Console.WriteLine("STT: Whisper retornou texto vazio/curto (ignorando).");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"STT: erro ao transcrever com Whisper: {ex.Message}");
        }
        finally
        {
            _finalizando = false;
            if (_iniciado && _entradaOnda != null && !(_tokenCancelamento?.IsCancellationRequested == true))
            {
                try { _entradaOnda.StartRecording(); } catch { /* ignore */ }
            }
        }
    }

    private async Task<string?> TranscrevaWavAsync(byte[] bytesWav, CancellationToken tokenCancelamento)
    {
        using var formulario = new MultipartFormDataContent();
        formulario.Add(new ByteArrayContent(bytesWav), "file", "audio.wav");
        formulario.Add(new StringContent(_configuracao.ModeloWhisper), "model");

        // whisper aceita "pt" / "en" etc. Transformamos pt-BR -> pt.
        var idioma = _configuracao.IdiomaFala;
        if (!string.IsNullOrWhiteSpace(idioma) && idioma.Contains('-'))
        {
            idioma = idioma.Split('-')[0];
        }
        if (!string.IsNullOrWhiteSpace(idioma))
        {
            formulario.Add(new StringContent(idioma), "language");
        }

        using var resposta = await _clienteHttp.PostAsync(
            "https://api.openai.com/v1/audio/transcriptions",
            formulario,
            tokenCancelamento).ConfigureAwait(false);

        var corpoResposta = await resposta.Content.ReadAsStringAsync(tokenCancelamento).ConfigureAwait(false);
        if (!resposta.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Erro na API do Whisper: {(int)resposta.StatusCode} - {corpoResposta}");
        }

        using var documento = JsonDocument.Parse(corpoResposta);
        if (documento.RootElement.TryGetProperty("text", out var texto))
        {
            return texto.GetString();
        }

        return null;
    }

    private static byte[] ConstruaWavAPartirDePcm16BitMono(byte[] bytespcm, int taxaAmostragem)
    {
        const short canais = 1;
        const short bitsPorAmostra = 16;

        int taxaByte = taxaAmostragem * canais * bitsPorAmostra / 8;
        short alinhamento = (short)(canais * bitsPorAmostra / 8);

        using var fluxoMemoria = new MemoryStream();
        using var escritorBinario = new BinaryWriter(fluxoMemoria, Encoding.UTF8, leaveOpen: true);

        escritorBinario.Write(Encoding.ASCII.GetBytes("RIFF"));
        escritorBinario.Write(36 + bytespcm.Length);
        escritorBinario.Write(Encoding.ASCII.GetBytes("WAVE"));

        escritorBinario.Write(Encoding.ASCII.GetBytes("fmt "));
        escritorBinario.Write(16);
        escritorBinario.Write((short)1); // PCM
        escritorBinario.Write(canais);
        escritorBinario.Write(taxaAmostragem);
        escritorBinario.Write(taxaByte);
        escritorBinario.Write(alinhamento);
        escritorBinario.Write(bitsPorAmostra);

        escritorBinario.Write(Encoding.ASCII.GetBytes("data"));
        escritorBinario.Write(bytespcm.Length);
        escritorBinario.Write(bytespcm);

        escritorBinario.Flush();
        return fluxoMemoria.ToArray();
    }

    private void ApagarEnunciadosPendentes()
    {
        while (_enunciados.Reader.TryRead(out _))
        {
            // drenando
        }
    }

    public void Dispose()
    {
        _ = PararAsync();
        try { _clienteHttp.Dispose(); } catch { /* ignore */ }
    }
}
