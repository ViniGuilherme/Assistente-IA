using System;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;

namespace FutebolAssistenteIA.Services;

public sealed class TextToSpeechService : IDisposable
{
    private readonly SpeechSynthesizer _synth;

    public TextToSpeechService()
    {
        _synth = new SpeechSynthesizer();

        try
        {
            // Tenta preferir uma voz PT-BR se estiver instalada.
            var voice = _synth.GetInstalledVoices()
                .FirstOrDefault(v => v.VoiceInfo?.Culture != null &&
                                     v.VoiceInfo.Culture.Name.Contains("pt-BR", StringComparison.OrdinalIgnoreCase));
            if (voice != null)
            {
                _synth.SelectVoice(voice.VoiceInfo.Name);
            }
        }
        catch
        {
            // Se falhar, usa a voz padrão do sistema.
        }

        // Ajustes leves: fala um pouco mais rápida/claramente audível.
        _synth.Rate = 0;
        _synth.Volume = 100;
    }

    public Task SpeakAsync(string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Task.CompletedTask;

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        EventHandler<SpeakCompletedEventArgs>? handler = null;
        handler = (_, __) =>
        {
            if (handler != null)
            {
                _synth.SpeakCompleted -= handler;
            }
            tcs.TrySetResult(true);
        };

        _synth.SpeakCompleted += handler;

        if (cancellationToken.CanBeCanceled)
        {
            cancellationToken.Register(() =>
            {
                try
                {
                    _synth.SpeakAsyncCancelAll();
                }
                catch
                {
                    // ignore
                }
                tcs.TrySetCanceled(cancellationToken);
            });
        }

        _synth.SpeakAsync(text);
        return tcs.Task;
    }

    public void Dispose()
    {
        try
        {
            _synth.Dispose();
        }
        catch
        {
            // ignore
        }
    }
}

