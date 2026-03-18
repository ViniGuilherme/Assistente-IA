using System;

namespace FutebolAssistenteIA.Config;

public sealed class AppConfig
{
    public required string OpenAIApiKey { get; init; }

    public string OpenAIModel { get; init; } = "gpt-4o-mini";
    public string WhisperModel { get; init; } = "whisper-1";

    public double Temperature { get; init; } = 0.9;
    public double TopP { get; init; } = 0.9;

    // pt-BR é essencial para o STT funcionar bem no português
    public string SpeechLanguage { get; init; } = "pt-BR";

    public int SpeechSampleRate { get; init; } = 16000;
    public int SpeechMinUtteranceMs { get; init; } = 600;
    public int SpeechSilenceToEndMs { get; init; } = 1100;
    // Ajuste fino dependendo do microfone/ambiente. Quanto maior, mais “silêncio” é exigido.
    // Valor mais baixo = mais sensível (mais fácil capturar fala).
    public int SpeechVoiceAmplitudeThreshold { get; init; } = 250;

    // Para respostas curtas como você pediu (ajuste se quiser).
    public int MaxResponseTokens { get; init; } = 256;

    public static AppConfig LoadFromEnvironment()
    {
        var openai = Environment.GetEnvironmentVariable("OPENAI_API_KEY");

        if (string.IsNullOrWhiteSpace(openai))
        {
            throw new InvalidOperationException("Defina a variável de ambiente OPENAI_API_KEY.");
        }

        return new AppConfig
        {
            OpenAIApiKey = openai.Trim(),
        };
    }
}

