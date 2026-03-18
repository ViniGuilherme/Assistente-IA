using FutebolAssistenteIA.Config;
using FutebolAssistenteIA.Core;
using FutebolAssistenteIA.Services;

Console.OutputEncoding = System.Text.Encoding.UTF8;

AppConfig config;
try
{
    config = AppConfig.LoadFromEnvironment();
}
catch (Exception ex)
{
    Console.WriteLine("Configuração ausente/invalidada.");
    Console.WriteLine(ex.Message);
    Console.WriteLine();
    Console.WriteLine("Defina as variáveis de ambiente:");
    Console.WriteLine("OPENAI_API_KEY");
    Console.WriteLine("AZURE_SPEECH_KEY");
    Console.WriteLine("AZURE_SPEECH_REGION");
    Console.WriteLine();
    Console.WriteLine("Depois execute o programa novamente.");
    return;
}

Console.WriteLine("Assistente técnico de futebol (voz) - inicializando...");
Console.WriteLine();
Console.WriteLine("Contexto inicial (opcional):");
Console.WriteLine("Ex.: Formação 4-3-3; pressão alta; você quer marcar por dentro; placar 1x0.");
Console.Write("Digite e pressione Enter (ou deixe em branco): ");
var initialContext = Console.ReadLine() ?? string.Empty;

using var speechToText = new SpeechToTextService(config);
using var textToSpeech = new TextToSpeechService();
var iaService = new IAService(config);
var manager = new AssistenteManager(iaService, speechToText, textToSpeech, initialContext);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
    Console.WriteLine();
    Console.WriteLine("Cancelando...");
};

await manager.RunAsync(cts.Token);

Console.WriteLine("Encerrado.");
