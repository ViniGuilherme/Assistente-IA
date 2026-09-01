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

public sealed class ServicoIA
{
    private readonly ConfiguradorApp _configuracao;
    private readonly HttpClient _clienteHttp;

    public ServicoIA(ConfiguradorApp configuracao, HttpClient? clienteHttp = null)
    {
        _configuracao = configuracao;
        _clienteHttp = clienteHttp ?? new HttpClient();
        _clienteHttp.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _configuracao.ChaveAPIOpenAI);
    }

    public async Task<string> ObterRespostaAssistenteAsync(
        IReadOnlyList<Mensagem> conversa,
        string contextoJogo,
        CancellationToken tokenCancelamento)
    {
        var indicadorSistema = ConstrutorIndicador.ConstruaIndicadorSistema(contextoJogo);

        // A OpenAI espera: messages com roles "system" (1x) e depois "user"/"assistant".
        var mensagens = new List<object>
        {
            new { role = "system", content = indicadorSistema }
        };
        mensagens.AddRange(conversa.Select(m => new { role = m.Funcao, content = m.Conteudo }));

        var cargaRequisicao = new
        {
            model = _configuracao.ModeloOpenAI,
            temperature = _configuracao.Temperatura,
            top_p = _configuracao.TopP,
            max_tokens = _configuracao.TokensRespostaMaximo,
            messages = mensagens
        };

        var json = JsonSerializer.Serialize(cargaRequisicao);
        using var conteudo = new StringContent(json, Encoding.UTF8, "application/json");
        using var resposta = await _clienteHttp.PostAsync(
            "https://api.openai.com/v1/chat/completions",
            conteudo,
            tokenCancelamento);

        var corpoResposta = await resposta.Content.ReadAsStringAsync(tokenCancelamento);
        if (!resposta.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Erro na API da OpenAI: {(int)resposta.StatusCode} - {corpoResposta}");
        }

        using var documento = JsonDocument.Parse(corpoResposta);
        var respostaTexto = documento.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        if (string.IsNullOrWhiteSpace(respostaTexto))
        {
            return "Entendi. Me fala um pouco mais do cenário para eu sugerir uma mudança tática.";
        }

        return respostaTexto.Trim();
    }
}
