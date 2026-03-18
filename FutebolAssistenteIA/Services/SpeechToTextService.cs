using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;
using FutebolAssistenteIA.Config;

namespace FutebolAssistenteIA.Services;

public sealed class SpeechToTextService : IDisposable
{
    private readonly AppConfig _config;
    private SpeechConfig _speechConfig;
    private SpeechRecognizer? _recognizer;
    private readonly Channel<string> _utterances;
    private bool _isStarted;

    public SpeechToTextService(AppConfig config)
    {
        _config = config;

        _speechConfig = SpeechConfig.FromSubscription(_config.AzureSpeechKey, _config.AzureSpeechRegion);
        _speechConfig.SpeechRecognitionLanguage = _config.SpeechLanguage;

        _utterances = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_isStarted) return;

        ClearPendingUtterances();

        var audioConfig = AudioConfig.FromDefaultMicrophoneInput();
        _recognizer = new SpeechRecognizer(_speechConfig, audioConfig);

        _recognizer.Recognized += Recognizer_Recognized;
        _recognizer.Canceled += Recognizer_Canceled;
        _recognizer.SessionStopped += Recognizer_SessionStopped;

        // O SDK geralmente não recebe CancellationToken aqui; usamos o token no loop do consumidor.
        await _recognizer.StartContinuousRecognitionAsync().ConfigureAwait(false);
        _isStarted = true;
    }

    public async Task StopAsync()
    {
        if (!_isStarted || _recognizer is null) return;

        try
        {
            await _recognizer.StopContinuousRecognitionAsync().ConfigureAwait(false);
        }
        catch
        {
            // Em alguns cenários o SDK pode falhar ao parar (por exemplo, se a sessão já encerrou).
        }
        finally
        {
            try
            {
                _recognizer.Recognized -= Recognizer_Recognized;
                _recognizer.Canceled -= Recognizer_Canceled;
                _recognizer.SessionStopped -= Recognizer_SessionStopped;
                _recognizer.Dispose();
            }
            catch
            {
                // Nada a fazer além de seguir.
            }

            _recognizer = null;
            _isStarted = false;
            ClearPendingUtterances();
        }
    }

    public async Task<string> WaitForNextUtteranceAsync(CancellationToken cancellationToken)
    {
        return await _utterances.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
    }

    private void Recognizer_Recognized(object? sender, SpeechRecognitionEventArgs e)
    {
        try
        {
            if (e.Result.Reason != ResultReason.RecognizedSpeech) return;

            var text = e.Result.Text;
            if (string.IsNullOrWhiteSpace(text)) return;

            // Importante: evento pode disparar com texto repetido/fragementado.
            // O "mundo real" do Azure já tenta entregar a frase final, mas ainda assim filtramos.
            var normalized = text.Trim();
            if (normalized.Length < 2) return;

            _utterances.Writer.TryWrite(normalized);
        }
        catch
        {
            // Evita que exceções no handler derrubem o processo.
        }
    }

    private static void Recognizer_Canceled(object? sender, SpeechRecognitionCanceledEventArgs e)
    {
        // Pode logar se quiser. Por enquanto, ignoramos para não poluir.
        _ = e;
    }

    private static void Recognizer_SessionStopped(object? sender, SessionEventArgs e)
    {
        _ = e;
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
        _recognizer?.Dispose();
    }
}

