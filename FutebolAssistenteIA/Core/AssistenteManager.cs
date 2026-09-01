using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FutebolAssistenteIA.Models;
using FutebolAssistenteIA.Services;

namespace FutebolAssistenteIA.Core;

public sealed class GerenciadorAssistente
{
    private const int MensagensHistoricoMaximo = 10;

    private readonly ServicoIA _servicoIA;
    private readonly ServicoEntradaVoz _servicoEntradaVoz;
    private readonly ServicoSaidaVoz _servicoSaidaVoz;

    private readonly List<Mensagem> _historico = new();
    private string _contextoJogo;

    public GerenciadorAssistente(
        ServicoIA servicoIA,
        ServicoEntradaVoz servicoEntradaVoz,
        ServicoSaidaVoz servicoSaidaVoz,
        string contextoJogoInicial)
    {
        _servicoIA = servicoIA;
        _servicoEntradaVoz = servicoEntradaVoz;
        _servicoSaidaVoz = servicoSaidaVoz;
        _contextoJogo = contextoJogoInicial ?? string.Empty;
    }

    public async Task ExecutarAsync(CancellationToken tokenCancelamento)
    {
        Console.WriteLine();
        Console.WriteLine("Assistente técnico por voz iniciado.");
        Console.WriteLine("Diga 'sair' para encerrar a aplicação.");
        Console.WriteLine("Dica (extra): você pode atualizar o contexto dizendo 'contexto: ...'.");
        Console.WriteLine();

        await _servicoEntradaVoz.IniciarAsync(tokenCancelamento);

        try
        {
            while (!tokenCancelamento.IsCancellationRequested)
            {
                var enunciado = (await _servicoEntradaVoz.AguardarProximoEnunciadoAsync(tokenCancelamento)).Trim();
                if (enunciado.Length == 0) continue;

                Console.WriteLine($"Você: {enunciado}");

                // Pausa o microfone durante a fala da IA.
                await _servicoEntradaVoz.PararAsync();

                if (EhComandoSaida(enunciado))
                {
                    break;
                }

                if (TentarExtrairAtualizacaoContexto(enunciado, out var novoContexto))
                {
                    _contextoJogo = novoContexto;
                    var confirmacao = "Contexto atualizado. Pode continuar descrevendo o que está acontecendo.";
                    Console.WriteLine($"Assistente: {confirmacao}");
                    await _servicoSaidaVoz.FaleAsync(confirmacao, tokenCancelamento);
                    await _servicoEntradaVoz.IniciarAsync(tokenCancelamento);
                    continue;
                }

                _historico.Add(new Mensagem("user", enunciado));
                ApagarHistoricoAntigo();

                var resposta = await _servicoIA.ObterRespostaAssistenteAsync(_historico, _contextoJogo, tokenCancelamento);
                Console.WriteLine($"Assistente: {resposta}");

                _historico.Add(new Mensagem("assistant", resposta));
                ApagarHistoricoAntigo();

                await _servicoSaidaVoz.FaleAsync(resposta, tokenCancelamento);
                await _servicoEntradaVoz.IniciarAsync(tokenCancelamento);
            }
        }
        finally
        {
            await _servicoEntradaVoz.PararAsync();
        }
    }

    private static bool EhComandoSaida(string texto)
    {
        var t = texto.Trim().ToLowerInvariant();
        return t is "sair" or "encerrar" or "exit" or "pare";
    }

    private static bool TentarExtrairAtualizacaoContexto(string texto, out string novoContexto)
    {
        // Ex.: "contexto: estou com 4-3-3 e quero marcar mais alto"
        novoContexto = string.Empty;

        var trimmed = texto.Trim();
        if (trimmed.StartsWith("contexto:", StringComparison.OrdinalIgnoreCase))
        {
            novoContexto = trimmed.Substring("contexto:".Length).Trim();
            return novoContexto.Length > 0;
        }

        if (trimmed.StartsWith("/contexto", StringComparison.OrdinalIgnoreCase))
        {
            var idx = trimmed.IndexOf(':');
            if (idx >= 0 && idx < trimmed.Length - 1)
            {
                novoContexto = trimmed[(idx + 1)..].Trim();
                return novoContexto.Length > 0;
            }
        }

        return false;
    }

    private void ApagarHistoricoAntigo()
    {
        if (_historico.Count <= MensagensHistoricoMaximo) return;

        var quantidadeRemover = _historico.Count - MensagensHistoricoMaximo;
        _historico.RemoveRange(0, quantidadeRemover);
    }
}

