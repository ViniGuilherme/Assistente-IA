using FutebolAssistenteIA.Config;
using FutebolAssistenteIA.Core;
using FutebolAssistenteIA.Services;

Console.OutputEncoding = System.Text.Encoding.UTF8;

ConfiguradorApp configuracao;
try
{
    configuracao = ConfiguradorApp.CarregarDoAmbiente();
}
catch (Exception ex)
{
    Console.WriteLine("Configuração ausente/invalidada.");
    Console.WriteLine(ex.Message);
    Console.WriteLine();
    Console.WriteLine("Defina as variáveis de ambiente:");
    Console.WriteLine("OPENAI_API_KEY");
    Console.WriteLine();
    Console.WriteLine("Depois execute o programa novamente.");
    return;
}

Console.WriteLine("Assistente técnico de futebol (voz) - inicializando...");
Console.WriteLine();
Console.WriteLine("Contexto inicial (opcional):");
Console.WriteLine("Ex.: Formação 4-3-3; pressão alta; você quer marcar por dentro; placar 1x0.");
Console.Write("Digite e pressione Enter (ou deixe em branco): ");
var contextoInicial = Console.ReadLine() ?? string.Empty;

using var entradaVoz = new ServicoEntradaVoz(configuracao);
using var saidaVoz = new ServicoSaidaVoz();
var servicoIA = new ServicoIA(configuracao);
var gerenciador = new GerenciadorAssistente(servicoIA, entradaVoz, saidaVoz, contextoInicial);

using var tokenCancelamento = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    tokenCancelamento.Cancel();
    Console.WriteLine();
    Console.WriteLine("Cancelando...");
};

await gerenciador.ExecutarAsync(tokenCancelamento.Token);

Console.WriteLine("Encerrado.");
