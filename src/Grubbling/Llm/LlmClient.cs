using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Grubbling.Llm;

// One client for any OpenAI-compatible chat API. OpenAI speaks this protocol, and so does Ollama on its
// /v1 address. That is why there is one client here and not one per provider. Each call names the model to use.
// Every chat call is counted in the AI usage, failed or not, so the Economy tab can show what the AI cost.
// The limit is null only in tests that do not need it.
public sealed partial class LlmClient(HttpClient http, AiUsageStore usage, AiLimit? limit = null)
{
    // A provider's error page can be long. Keep enough to explain the failure, no more.
    const int MaxErrorBodyLength = 500;

    // A server can list hundreds of models. The panel only needs a menu, so the list is cut here.
    public const int MaxListedModels = 200;

    static readonly JsonSerializerOptions ReplyOptions = new(JsonSerializerDefaults.Web);

    // Sends the system prompt first, then the conversation, and returns the text the model wrote.
    // The caller parses that text. This class only moves text.
    // The model's timeout covers the whole call. The HTTP client has no timeout of its own, so a slow model is
    // cut off here. The caller then sees an OperationCanceledException that it did not ask for.
    public async Task<string> CompleteJsonAsync(
        ResolvedModel model,
        string systemPrompt,
        IReadOnlyList<ChatMessage> messages,
        CancellationToken ct = default)
    {
        RequireModel(model);

        var text = await CountedAsync(model, () => PostJsonAsync(model, systemPrompt, messages, ct), ct);
        return ReadContent(text);
    }

    // The reply's text when the call succeeded. Any failure throws.
    async Task<string> PostJsonAsync(ResolvedModel model, string systemPrompt, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(model.TimeoutSeconds));

        var (status, text) = await PostAsync(model, BuildBody(model, systemPrompt, messages, asJson: true), timeout.Token);
        if (IsFormatRejected(status, text))
        {
            // Some servers reject response_format. Asking once more without it lets them answer.
            // The drafter still checks the JSON itself, so nothing is trusted only because of this flag.
            (status, text) = await PostAsync(model, BuildBody(model, systemPrompt, messages, asJson: false), timeout.Token);
        }

        if (!IsSuccess(status))
        {
            throw BuildError(model.ApiKey, status, text);
        }

        return text;
    }

    // Sends the conversation with the tools the model may call. It returns what the model wrote and the calls it asked for.
    // The caller runs the tools and sends their answers back in the next call. The timeout and the errors are the same as
    // CompleteJsonAsync. A model that cannot call tools refuses the tools here, and that becomes ToolsNotSupportedException.
    // When onText is given, the reply is streamed and onText gets each piece of text as the model writes it.
    public async Task<ToolTurn> CompleteWithToolsAsync(
        ResolvedModel model,
        string systemPrompt,
        IReadOnlyList<ToolChatMessage> messages,
        IReadOnlyList<ToolSpec> tools,
        CancellationToken ct,
        Action<string>? onText = null)
    {
        RequireModel(model);

        var text = await CountedAsync(model, () => PostToolsAsync(model, systemPrompt, messages, tools, onText, ct), ct);
        return ReadTurn(text);
    }

    // The reply's text when the call succeeded. Any failure throws.
    async Task<string> PostToolsAsync(
        ResolvedModel model,
        string systemPrompt,
        IReadOnlyList<ToolChatMessage> messages,
        IReadOnlyList<ToolSpec> tools,
        Action<string>? onText,
        CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(model.TimeoutSeconds));

        var body = BuildToolBody(model, systemPrompt, messages, tools);
        var (status, text) = await PostToolBodyAsync(model, body, onText, timeout.Token);
        if (IsReasoningRejected(status, text))
        {
            // OpenAI refuses tools together with reasoning on this API, even at the model's default level, and asks for
            // "none". The agent then runs without that model's extra thinking. A 400 costs no tokens, so it is simply asked
            // again on every turn.
            body["reasoning_effort"] = "none";
            (status, text) = await PostToolBodyAsync(model, body, onText, timeout.Token);
        }

        if (IsToolsRejected(status, text))
        {
            throw new ToolsNotSupportedException(ShortenBody(HideKey(model.ApiKey, text)));
        }

        if (!IsSuccess(status))
        {
            throw BuildError(model.ApiKey, status, text);
        }

        return text;
    }

    // Streams the reply when someone wants the text as it comes. A server that refuses to stream is asked for a whole reply.
    async Task<(HttpStatusCode Status, string Body)> PostToolBodyAsync(
        ResolvedModel model,
        Dictionary<string, object?> body,
        Action<string>? onText,
        CancellationToken ct)
    {
        if (onText is null)
        {
            return await PostAsync(model, body, ct);
        }

        AskForStream(body);
        var (status, text) = await PostStreamAsync(model, body, onText, ct);
        if (!IsStreamRejected(status, text))
        {
            return (status, text);
        }

        AskForWholeReply(body);
        return await PostAsync(model, body, ct);
    }

    // Runs one call and counts it. A call the caller cancelled is not counted: it was not the AI's doing. A timeout is,
    // as a failed call.
    // Nothing is sent, or counted, when the day's limit is reached.
    async Task<string> CountedAsync(ResolvedModel model, Func<Task<string>> call, CancellationToken ct)
    {
        if (limit is not null)
        {
            await limit.RequireRoomAsync(ct);
        }

        string text;
        try
        {
            text = await call();
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            await CountAsync(model, failed: true, null);
            throw;
        }

        await CountAsync(model, failed: false, UsageOf(text));
        return text;
    }

    // Counting must never break a call, so a file that cannot be written is let go.
    async Task CountAsync(ResolvedModel model, bool failed, TokenUsage? tokens)
    {
        try
        {
            await usage.AddAsync(model, failed, tokens);
        }
        catch (IOException)
        {
        }
    }

    // The tokens a reply says it used. Null when it says nothing or is not JSON: the reading after this says why.
    static TokenUsage? UsageOf(string text)
    {
        try
        {
            return ReadUsage(JsonSerializer.Deserialize<CompletionReply>(text, ReplyOptions)?.Usage);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The names the server lists for its models, sorted and cut to MaxListedModels. The provider's key and timeout are used.
    public async Task<IReadOnlyList<string>> ListModelNamesAsync(AiProvider provider, CancellationToken ct = default)
    {
        RequireBaseUrl(provider.BaseUrl);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(provider.TimeoutSeconds));

        using var request = new HttpRequestMessage(HttpMethod.Get, BuildModelsUri(provider.BaseUrl));
        AddAuthorization(request, provider.ApiKey);

        using var response = await http.SendAsync(request, timeout.Token);
        var text = await response.Content.ReadAsStringAsync(timeout.Token);
        if (!IsSuccess(response.StatusCode))
        {
            throw BuildError(provider.ApiKey, response.StatusCode, text);
        }

        return ReadModelNames(text);
    }

    static void RequireModel(ResolvedModel model)
    {
        RequireBaseUrl(model.BaseUrl);

        if (string.IsNullOrWhiteSpace(model.Model))
        {
            throw new InvalidOperationException("The AI model has no name. Edit it in Grubbling's Settings tab.");
        }
    }

    static void RequireBaseUrl(string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new InvalidOperationException("The AI provider has no base URL. Edit it in Grubbling's Settings tab.");
        }
    }

    async Task<(HttpStatusCode Status, string Body)> PostAsync(ResolvedModel model, object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BuildUri(model.BaseUrl));
        AddAuthorization(request, model.ApiKey);
        request.Content = JsonContent.Create(body);

        using var response = await http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        return (response.StatusCode, text);
    }

    static Uri BuildUri(string baseUrl)
    {
        return new Uri($"{baseUrl.TrimEnd('/')}/chat/completions");
    }

    static Uri BuildModelsUri(string baseUrl)
    {
        return new Uri($"{baseUrl.TrimEnd('/')}/models");
    }

    // Ollama needs no key, so the header is sent only when a key is set. Sending an empty bearer token would fail.
    static void AddAuthorization(HttpRequestMessage request, string? apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return;
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
    }

    // response_format asks the API to return only a JSON object, so the drafter gets parseable text.
    // The second form leaves it out, for the servers that refuse it.
    // Temperature, the reasoning level and the speed are sent only when the model sets them. Some models refuse any
    // temperature, and the level and speed are OpenAI's names, which other servers may refuse.
    static Dictionary<string, object?> BuildBody(ResolvedModel model, string systemPrompt, IReadOnlyList<ChatMessage> messages, bool asJson)
    {
        var body = BuildRequestBody(model, WithSystemPrompt(systemPrompt, messages));

        if (asJson)
        {
            body["response_format"] = new { type = "json_object" };
        }

        return body;
    }

    // The same request with tools. The tools are left out when there are none, since a server may refuse an empty list.
    static Dictionary<string, object?> BuildToolBody(ResolvedModel model, string systemPrompt, IReadOnlyList<ToolChatMessage> messages, IReadOnlyList<ToolSpec> tools)
    {
        var body = BuildRequestBody(model, WithSystemPrompt(systemPrompt, messages));

        if (tools.Count > 0)
        {
            body["tools"] = tools.Select(ToolJson).ToList();
        }

        return body;
    }

    // The system prompt goes first, then the conversation in its order.
    static List<object> WithSystemPrompt(string systemPrompt, IEnumerable<object> messages)
    {
        var all = new List<object> { new ChatMessage("system", systemPrompt) };
        all.AddRange(messages);
        return all;
    }

    static object ToolJson(ToolSpec tool)
    {
        return new
        {
            type = "function",
            function = new { name = tool.Name, description = tool.Description, parameters = tool.Parameters }
        };
    }

    // The settings every call shares: the model, the messages, and the temperature, reasoning level and speed when the
    // model sets them. Some models refuse any temperature, and the level and speed are OpenAI's names, which other servers may refuse.
    static Dictionary<string, object?> BuildRequestBody(ResolvedModel model, List<object> messages)
    {
        var body = new Dictionary<string, object?>
        {
            ["model"] = model.Model,
            ["messages"] = messages
        };

        if (model.Temperature is not null)
        {
            body["temperature"] = model.Temperature;
        }

        if (model.ReasoningEffort is not null)
        {
            body["reasoning_effort"] = model.ReasoningEffort;
        }

        if (model.Speed is not null)
        {
            body["service_tier"] = model.Speed;
        }

        return body;
    }

    static bool IsReasoningRejected(HttpStatusCode status, string text)
    {
        return status == HttpStatusCode.BadRequest && text.Contains("reasoning_effort", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsFormatRejected(HttpStatusCode status, string text)
    {
        return status == HttpStatusCode.BadRequest && text.Contains("response_format", StringComparison.OrdinalIgnoreCase);
    }

    // A model that cannot call tools answers 400 and says it in the message, such as "does not support tools" or
    // "Unrecognized request argument: tools". A 400 that only names the tools, such as a bad schema, is not this.
    static bool IsToolsRejected(HttpStatusCode status, string text)
    {
        if (status != HttpStatusCode.BadRequest || !text.Contains("tools", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string[] refusals = ["support", "unknown", "unrecognized"];
        return refusals.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    static bool IsSuccess(HttpStatusCode status)
    {
        var code = (int)status;
        return code is >= 200 and <= 299;
    }

    // A reply without the text we need is the provider misbehaving, not a bad draft. It is reported as an HTTP
    // failure, which the endpoints turn into 502.
    static string ReadContent(string text)
    {
        var reply = ParseReply(text);
        var content = reply.Choices?.FirstOrDefault()?.Message?.Content;

        if (string.IsNullOrWhiteSpace(content))
        {
            throw new HttpRequestException("The LLM reply has no message content.");
        }

        return content;
    }

    // A reply is text, or calls, or both. One with neither is the provider misbehaving, the same as an empty text reply.
    static ToolTurn ReadTurn(string text)
    {
        var reply = ParseToolReply(text);
        var message = reply.Choices?.FirstOrDefault()?.Message;
        var calls = (message?.ToolCalls ?? []).Select(ToCall).ToList();
        var content = message?.Content;
        if (string.IsNullOrWhiteSpace(content))
        {
            content = null;
        }

        if (content is null && calls.Count == 0)
        {
            throw new HttpRequestException("The LLM reply has no message content.");
        }

        return new ToolTurn(content, calls, ReadUsage(reply.Usage));
    }

    static ToolCall ToCall(ToolReplyCall call)
    {
        return new ToolCall(
            call.Id ?? string.Empty,
            call.Function?.Name ?? string.Empty,
            call.Function?.Arguments ?? "{}");
    }

    static TokenUsage? ReadUsage(ReplyUsage? usage)
    {
        if (usage is null)
        {
            return null;
        }

        return new TokenUsage(usage.PromptTokens ?? 0, usage.CompletionTokens ?? 0);
    }

    static ToolReply ParseToolReply(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<ToolReply>(text, ReplyOptions) ?? new ToolReply(null, null);
        }
        catch (JsonException ex)
        {
            throw new HttpRequestException("The LLM reply is not JSON.", ex);
        }
    }

    static CompletionReply ParseReply(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<CompletionReply>(text, ReplyOptions) ?? new CompletionReply(null);
        }
        catch (JsonException ex)
        {
            throw new HttpRequestException("The LLM reply is not JSON.", ex);
        }
    }

    static IReadOnlyList<string> ReadModelNames(string text)
    {
        var reply = ParseModelList(text);

        var names = new List<string>();
        foreach (var item in reply.Data ?? [])
        {
            if (!string.IsNullOrWhiteSpace(item.Id))
            {
                names.Add(item.Id);
            }
        }

        return names.Distinct().Order(StringComparer.Ordinal).Take(MaxListedModels).ToList();
    }

    static ModelListReply ParseModelList(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<ModelListReply>(text, ReplyOptions) ?? new ModelListReply(null);
        }
        catch (JsonException ex)
        {
            throw new HttpRequestException("The LLM's model list is not JSON.", ex);
        }
    }

    static HttpRequestException BuildError(string? apiKey, HttpStatusCode status, string body)
    {
        // The body usually says why (bad key, unknown model). Keep the start of it in the message.
        var shortBody = ShortenBody(HideKey(apiKey, body));

        return new HttpRequestException(
            $"LLM request failed with status {(int)status}: {shortBody}",
            null,
            status);
    }

    // Some servers echo the key back in an error body. The panel shows that message, so the key is replaced before it is shown.
    static string HideKey(string? apiKey, string body)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return body;
        }

        return body.Replace(apiKey, "[key]", StringComparison.Ordinal);
    }

    static string ShortenBody(string body)
    {
        return body.Length > MaxErrorBodyLength ? body[..MaxErrorBodyLength] : body;
    }
}
