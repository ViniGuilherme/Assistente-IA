using System;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;

namespace FutebolAssistenteIA.Services;

public sealed class ServicoSaidaVoz : IDisposable
{
    private readonly SpeechSynthesizer _sintetizador;

    public ServicoSaidaVoz()
    {
        _sintetizador = new SpeechSynthesizer();

        try
        {
            // Tenta preferir uma voz PT-BR se estiver instalada.
            var voz = _sintetizador.GetInstalledVoices()
                .FirstOrDefault(v => v.VoiceInfo?.Culture != null &&
                                     v.VoiceInfo.Culture.Name.Contains("pt-BR", StringComparison.OrdinalIgnoreCase));
            if (voz != null)
            {
                _sintetizador.SelectVoice(voz.VoiceInfo.Name);
            }
        }
        catch
        {
            // Se falhar, usa a voz padrão do sistema.
        }

        // Ajustes leves: fala um pouco mais rápida/claramente audível.
        _sintetizador.Rate = 0;
        _sintetizador.Volume = 100;
    }

    public Task FaleAsync(string texto, CancellationToken tokenCancelamento)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return Task.CompletedTask;

        var fonteCompletacaoTarefa = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        EventHandler<SpeakCompletedEventArgs>? manipulador = null;
        manipulador = (_, __) =>
        {
            if (manipulador != null)
            {
                _sintetizador.SpeakCompleted -= manipulador;
            }
            fonteCompletacaoTarefa.TrySetResult(true);
        };

        _sintetizador.SpeakCompleted += manipulador;

        if (tokenCancelamento.CanBeCanceled)
        {
            tokenCancelamento.Register(() =>
            {
                try
                {
                    _sintetizador.SpeakAsyncCancelAll();
                }
                catch
                {
                    // ignore
                }
                fonteCompletacaoTarefa.TrySetCanceled(tokenCancelamento);
            });
        }

        _sintetizador.SpeakAsync(texto);
        return fonteCompletacaoTarefa.Task;
    }

    public void Dispose()
    {
        try
        {
            _sintetizador.Dispose();
        }
        catch
        {
            // ignore
        }
    }
}
