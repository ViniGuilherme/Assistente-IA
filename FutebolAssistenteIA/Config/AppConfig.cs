using System;

namespace FutebolAssistenteIA.Config;

public sealed class ConfiguradorApp
{
    public required string ChaveAPIOpenAI { get; init; }

    public string ModeloOpenAI { get; init; } = "gpt-4o-mini";
    public string ModeloWhisper { get; init; } = "whisper-1";

    public double Temperatura { get; init; } = 0.9;
    public double TopP { get; init; } = 0.9;

    // pt-BR é essencial para o STT funcionar bem no português
    public string IdiomaFala { get; init; } = "pt-BR";

    public int TaxaAmostragemFala { get; init; } = 16000;
    public int DuracaoMinimaFalaMs { get; init; } = 600;
    public int DuracaoSilencioTerminoMs { get; init; } = 1100;
    // Ajuste fino dependendo do microfone/ambiente. Quanto maior, mais "silêncio" é exigido.
    // Valor mais baixo = mais sensível (mais fácil capturar fala).
    public int LimiarAmplitudeVoz { get; init; } = 250;

    // Para respostas curtas como você pediu (ajuste se quiser).
    public int TokensRespostaMaximo { get; init; } = 256;

    public static ConfiguradorApp CarregarDoAmbiente()
    {
        var openai = Environment.GetEnvironmentVariable("OPENAI_API_KEY");

        if (string.IsNullOrWhiteSpace(openai))
        {
            throw new InvalidOperationException("Defina a variável de ambiente OPENAI_API_KEY.");
        }

        return new ConfiguradorApp
        {
            ChaveAPIOpenAI = openai.Trim(),
        };
    }
}

