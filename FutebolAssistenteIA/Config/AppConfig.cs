using System;

namespace FutebolAssistenteIA.Config;

public sealed class AppConfig
{
    public required string OpenAIApiKey { get; init; }

    public required string AzureSpeechKey { get; init; }
    public required string AzureSpeechRegion { get; init; }

    public string OpenAIModel { get; init; } = "gpt-4o-mini";

    public double Temperature { get; init; } = 0.9;
    public double TopP { get; init; } = 0.9;

    // pt-BR é essencial para o STT funcionar bem no português
    public string SpeechLanguage { get; init; } = "pt-BR";

    // Para respostas curtas como você pediu (ajuste se quiser).
    public int MaxResponseTokens { get; init; } = 256;

    public static AppConfig LoadFromEnvironment()
    {
        var openai = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        var azureKey = Environment.GetEnvironmentVariable("AZURE_SPEECH_KEY");
        var azureRegion = Environment.GetEnvironmentVariable("AZURE_SPEECH_REGION");

        if (string.IsNullOrWhiteSpace(openai))
        {
            throw new InvalidOperationException("Defina a variável de ambiente OPENAI_API_KEY.");
        }

        if (string.IsNullOrWhiteSpace(azureKey) || string.IsNullOrWhiteSpace(azureRegion))
        {
            throw new InvalidOperationException(
                "Defina as variáveis de ambiente AZURE_SPEECH_KEY e AZURE_SPEECH_REGION.");
        }

        return new AppConfig
        {
            OpenAIApiKey = openai.Trim(),
            AzureSpeechKey = azureKey.Trim(),
            AzureSpeechRegion = azureRegion.Trim()
        };
    }
}

