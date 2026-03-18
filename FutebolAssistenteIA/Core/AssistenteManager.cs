using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FutebolAssistenteIA.Models;
using FutebolAssistenteIA.Services;

namespace FutebolAssistenteIA.Core;

public sealed class AssistenteManager
{
    private const int MaxHistoryMessages = 10;

    private readonly IAService _iaService;
    private readonly SpeechToTextService _speechToTextService;
    private readonly TextToSpeechService _textToSpeechService;

    private readonly List<Message> _history = new();
    private string _gameContext;

    public AssistenteManager(
        IAService iaService,
        SpeechToTextService speechToTextService,
        TextToSpeechService textToSpeechService,
        string initialGameContext)
    {
        _iaService = iaService;
        _speechToTextService = speechToTextService;
        _textToSpeechService = textToSpeechService;
        _gameContext = initialGameContext ?? string.Empty;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        Console.WriteLine();
        Console.WriteLine("Assistente técnico por voz iniciado.");
        Console.WriteLine("Diga 'sair' para encerrar a aplicação.");
        Console.WriteLine("Dica (extra): você pode atualizar o contexto dizendo 'contexto: ...'.");
        Console.WriteLine();

        await _speechToTextService.StartAsync(cancellationToken);

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var utterance = (await _speechToTextService.WaitForNextUtteranceAsync(cancellationToken)).Trim();
                if (utterance.Length == 0) continue;

                Console.WriteLine($"Você: {utterance}");

                // Pausa o microfone durante a fala da IA.
                await _speechToTextService.StopAsync();

                if (IsExitCommand(utterance))
                {
                    break;
                }

                if (TryExtractContextUpdate(utterance, out var newContext))
                {
                    _gameContext = newContext;
                    var confirm = "Contexto atualizado. Pode continuar descrevendo o que está acontecendo.";
                    Console.WriteLine($"Assistente: {confirm}");
                    await _textToSpeechService.SpeakAsync(confirm, cancellationToken);
                    await _speechToTextService.StartAsync(cancellationToken);
                    continue;
                }

                _history.Add(new Message("user", utterance));
                TrimHistory();

                var reply = await _iaService.GetAssistantReplyAsync(_history, _gameContext, cancellationToken);
                Console.WriteLine($"Assistente: {reply}");

                _history.Add(new Message("assistant", reply));
                TrimHistory();

                await _textToSpeechService.SpeakAsync(reply, cancellationToken);
                await _speechToTextService.StartAsync(cancellationToken);
            }
        }
        finally
        {
            await _speechToTextService.StopAsync();
        }
    }

    private static bool IsExitCommand(string text)
    {
        var t = text.Trim().ToLowerInvariant();
        return t is "sair" or "encerrar" or "exit" or "pare";
    }

    private static bool TryExtractContextUpdate(string text, out string newContext)
    {
        // Ex.: "contexto: estou com 4-3-3 e quero marcar mais alto"
        newContext = string.Empty;

        var trimmed = text.Trim();
        if (trimmed.StartsWith("contexto:", StringComparison.OrdinalIgnoreCase))
        {
            newContext = trimmed.Substring("contexto:".Length).Trim();
            return newContext.Length > 0;
        }

        if (trimmed.StartsWith("/contexto", StringComparison.OrdinalIgnoreCase))
        {
            var idx = trimmed.IndexOf(':');
            if (idx >= 0 && idx < trimmed.Length - 1)
            {
                newContext = trimmed[(idx + 1)..].Trim();
                return newContext.Length > 0;
            }
        }

        return false;
    }

    private void TrimHistory()
    {
        if (_history.Count <= MaxHistoryMessages) return;

        var removeCount = _history.Count - MaxHistoryMessages;
        _history.RemoveRange(0, removeCount);
    }
}

