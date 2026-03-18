using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FutebolAssistenteIA.Config;
using FutebolAssistenteIA.Models;
using FutebolAssistenteIA.Utils;

namespace FutebolAssistenteIA.Services;

public sealed class IAService
{
    private readonly AppConfig _config;
    private readonly HttpClient _httpClient;

    public IAService(AppConfig config, HttpClient? httpClient = null)
    {
        _config = config;
        _httpClient = httpClient ?? new HttpClient();
        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _config.OpenAIApiKey);
    }

    public async Task<string> GetAssistantReplyAsync(
        IReadOnlyList<Message> conversation,
        string gameContext,
        CancellationToken cancellationToken)
    {
        var systemPrompt = PromptBuilder.BuildSystemPrompt(gameContext);

        // A OpenAI espera: messages com roles "system" (1x) e depois "user"/"assistant".
        var messages = new List<object>
        {
            new { role = "system", content = systemPrompt }
        };
        messages.AddRange(conversation.Select(m => new { role = m.Role, content = m.Content }));

        var requestPayload = new
        {
            model = _config.OpenAIModel,
            temperature = _config.Temperature,
            top_p = _config.TopP,
            max_tokens = _config.MaxResponseTokens,
            messages
        };

        var json = JsonSerializer.Serialize(requestPayload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _httpClient.PostAsync(
            "https://api.openai.com/v1/chat/completions",
            content,
            cancellationToken);

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Erro na API da OpenAI: {(int)response.StatusCode} - {responseBody}");
        }

        using var doc = JsonDocument.Parse(responseBody);
        var reply = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        if (string.IsNullOrWhiteSpace(reply))
        {
            return "Entendi. Me fala um pouco mais do cenário para eu sugerir uma mudança tática.";
        }

        return reply.Trim();
    }
}

