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

public sealed class SpeechToTextService : IDisposable
{
    private readonly AppConfig _config;
    private readonly HttpClient _httpClient;
    private readonly Channel<string> _utterances;

    private readonly object _sync = new();
    private WaveInEvent? _waveIn;
    private MemoryStream _pcmBuffer;

    private CancellationTokenSource? _cts;
    private bool _isStarted;
    private bool _voiceActive;
    private bool _finalizing;
    private DateTime _utteranceStartUtc;
    private DateTime _lastVoiceUtc;
    private DateTime _lastDebugUtc = DateTime.MinValue;

    public SpeechToTextService(AppConfig config)
    {
        _config = config;
        _httpClient = new HttpClient();
        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _config.OpenAIApiKey);

        _utterances = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        _pcmBuffer = new MemoryStream();
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_isStarted) return Task.CompletedTask;

        ClearPendingUtterances();
        ResetUtteranceState();

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var waveFormat = new WaveFormat(_config.SpeechSampleRate, 16, 1);
        _waveIn = new WaveInEvent
        {
            WaveFormat = waveFormat,
            BufferMilliseconds = 50 // mais responsivo pra detectar silêncio
        };

        _waveIn.DataAvailable += OnDataAvailable;
        _waveIn.RecordingStopped += OnRecordingStopped;

        try
        {
            _waveIn.StartRecording();
            Console.WriteLine("STT: ouvindo microfone (Whisper).");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"STT: falha ao iniciar gravação do microfone: {ex.Message}");
            throw;
        }
        _isStarted = true;
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        if (!_isStarted) return Task.CompletedTask;
        _isStarted = false;

        try { _cts?.Cancel(); } catch { /* ignore */ }

        var waveIn = _waveIn;
        _waveIn = null;

        if (waveIn != null)
        {
            try { waveIn.DataAvailable -= OnDataAvailable; } catch { /* ignore */ }
            try { waveIn.RecordingStopped -= OnRecordingStopped; } catch { /* ignore */ }
            try { waveIn.StopRecording(); } catch { /* ignore */ }
            try { waveIn.Dispose(); } catch { /* ignore */ }
        }

        _cts?.Dispose();
        _cts = null;

        lock (_sync)
        {
            _pcmBuffer.Dispose();
            _pcmBuffer = new MemoryStream();
        }

        ResetUtteranceState();
        ClearPendingUtterances();
        return Task.CompletedTask;
    }

    public Task<string> WaitForNextUtteranceAsync(CancellationToken cancellationToken)
    {
        return _utterances.Reader.ReadAsync(cancellationToken).AsTask();
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        _ = sender;
        _ = e;
    }

    private void ResetUtteranceState()
    {
        lock (_sync)
        {
            _pcmBuffer.SetLength(0);
        }

        _voiceActive = false;
        _finalizing = false;
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        try
        {
            if (!_isStarted) return;
            if (_cts?.IsCancellationRequested == true) return;

            // Calcula “energia” aproximada via amplitude máxima.
            int maxAbs = 0;
            for (int i = 0; i < e.BytesRecorded; i += 2)
            {
                short sample = BitConverter.ToInt16(e.Buffer, i);
                int abs = Math.Abs(sample);
                if (abs > maxAbs) maxAbs = abs;
            }

            bool isVoice = maxAbs >= _config.SpeechVoiceAmplitudeThreshold;
            var now = DateTime.UtcNow;

            byte[]? pcmSnapshot = null;

            lock (_sync)
            {
                // Log leve 1x/s para sabermos se o sistema está “ouvindo” e se o threshold está sendo atingido.
                if ((now - _lastDebugUtc).TotalMilliseconds >= 1000)
                {
                    _lastDebugUtc = now;
                    Console.WriteLine($"STT debug: maxAbs={maxAbs} voiceActive={_voiceActive}");
                }

                if (isVoice)
                {
                    if (!_voiceActive)
                    {
                        _voiceActive = true;
                        _utteranceStartUtc = now;
                        _lastVoiceUtc = now;
                        _pcmBuffer.SetLength(0);
                        Console.WriteLine("STT: voz detectada, gravando até parar.");
                    }

                    _lastVoiceUtc = now;
                    _pcmBuffer.Write(e.Buffer, 0, e.BytesRecorded);
                    return;
                }

                if (!_voiceActive)
                {
                    return; // ainda está no silêncio inicial
                }

                // Ainda “dentro” da fala: bufferiza tudo até encerrar por silêncio.
                _pcmBuffer.Write(e.Buffer, 0, e.BytesRecorded);

                var utteranceMs = (now - _utteranceStartUtc).TotalMilliseconds;
                var silenceMs = (now - _lastVoiceUtc).TotalMilliseconds;

                if (!_finalizing &&
                    utteranceMs >= _config.SpeechMinUtteranceMs &&
                    silenceMs >= _config.SpeechSilenceToEndMs)
                {
                    _finalizing = true;
                    pcmSnapshot = _pcmBuffer.ToArray();

                    _voiceActive = false;
                    _pcmBuffer.SetLength(0);
                    Console.WriteLine("STT: fim de fala detectado. Enviando ao Whisper...");
                }
            }

            if (pcmSnapshot != null)
            {
                try { _waveIn?.StopRecording(); } catch { /* ignore */ }
                _ = Task.Run(async () => await TranscribeAndEmitAsync(pcmSnapshot).ConfigureAwait(false));
            }
        }
        catch
        {
            // Evita que erros no handler matem o processo.
        }
    }

    private async Task TranscribeAndEmitAsync(byte[] pcmSnapshot)
    {
        try
        {
            if (_cts?.IsCancellationRequested == true) return;

            var wavBytes = BuildWavFromPcm16BitMono(pcmSnapshot, _config.SpeechSampleRate);
            var text = await TranscribeWavAsync(wavBytes, _cts?.Token ?? CancellationToken.None).ConfigureAwait(false);
            text = text?.Trim() ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(text) && text.Length >= 2)
            {
                Console.WriteLine($"STT: Whisper retornou: {text}");
                _utterances.Writer.TryWrite(text);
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
            _finalizing = false;
            if (_isStarted && _waveIn != null && !(_cts?.IsCancellationRequested == true))
            {
                try { _waveIn.StartRecording(); } catch { /* ignore */ }
            }
        }
    }

    private async Task<string?> TranscribeWavAsync(byte[] wavBytes, CancellationToken cancellationToken)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(wavBytes), "file", "audio.wav");
        form.Add(new StringContent(_config.WhisperModel), "model");

        // whisper aceita "pt" / "en" etc. Transformamos pt-BR -> pt.
        var lang = _config.SpeechLanguage;
        if (!string.IsNullOrWhiteSpace(lang) && lang.Contains('-'))
        {
            lang = lang.Split('-')[0];
        }
        if (!string.IsNullOrWhiteSpace(lang))
        {
            form.Add(new StringContent(lang), "language");
        }

        using var response = await _httpClient.PostAsync(
            "https://api.openai.com/v1/audio/transcriptions",
            form,
            cancellationToken).ConfigureAwait(false);

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Erro na API do Whisper: {(int)response.StatusCode} - {responseBody}");
        }

        using var doc = JsonDocument.Parse(responseBody);
        if (doc.RootElement.TryGetProperty("text", out var text))
        {
            return text.GetString();
        }

        return null;
    }

    private static byte[] BuildWavFromPcm16BitMono(byte[] pcmBytes, int sampleRate)
    {
        const short channels = 1;
        const short bitsPerSample = 16;

        int byteRate = sampleRate * channels * bitsPerSample / 8;
        short blockAlign = (short)(channels * bitsPerSample / 8);

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);

        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + pcmBytes.Length);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));

        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write(channels);
        bw.Write(sampleRate);
        bw.Write(byteRate);
        bw.Write(blockAlign);
        bw.Write(bitsPerSample);

        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(pcmBytes.Length);
        bw.Write(pcmBytes);

        bw.Flush();
        return ms.ToArray();
    }

    private void ClearPendingUtterances()
    {
        while (_utterances.Reader.TryRead(out _))
        {
            // drenando
        }
    }

    public void Dispose()
    {
        _ = StopAsync();
        try { _httpClient.Dispose(); } catch { /* ignore */ }
    }
}

