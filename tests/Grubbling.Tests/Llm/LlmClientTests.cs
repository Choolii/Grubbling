using System.Net;
using System.Text.Json;
using Grubbling.Llm;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Llm;

public sealed class LlmClientTests : IDisposable
{
    // Where each test's client counts its calls (see AiUsageStore).
    readonly TempDirectory folder = new();

    public void Dispose()
    {
        folder.Dispose();
    }

    const string SystemPrompt = "You help people automate their home.";

    const string ReplyJson = """{"choices":[{"message":{"role":"assistant","content":"{\"kind\":\"questions\",\"questions\":[]}"}}]}""";

    const string ModelsJson = """{"object":"list","data":[{"id":"zeta-model"},{"id":"alpha-model"},{"id":"alpha-model"}]}""";

    [Fact]
    public async Task CompleteJsonAsync_PostsToChatCompletionsUnderBaseUrl()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(), SystemPrompt, [ChatMessage.User("Heat the floor at 06:30")]);

        Assert.Equal("POST", handler.Method);
        Assert.Equal("/v1/chat/completions", handler.Path);
    }

    [Theory]
    [InlineData("http://llm.test/v1")]
    [InlineData("http://llm.test/v1/")]
    public async Task CompleteJsonAsync_KeepsBasePathWithOrWithoutTrailingSlash(string baseUrl)
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(baseUrl: baseUrl), SystemPrompt, [ChatMessage.User("Hi")]);

        Assert.Equal("/v1/chat/completions", handler.Path);
    }

    [Fact]
    public async Task CompleteJsonAsync_SendsTheModelsName()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(model: "gpt-test"), SystemPrompt, [ChatMessage.User("Hi")]);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.Equal("gpt-test", body.RootElement.GetProperty("model").GetString());
    }

    [Fact]
    public async Task CompleteJsonAsync_PutsSystemPromptFirst_ThenConversationInOrder()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);
        var conversation = new List<ChatMessage>
        {
            ChatMessage.User("Water at 06:30"),
            ChatMessage.Assistant("Which heater?"),
            ChatMessage.User("The floor one")
        };

        await client.CompleteJsonAsync(ModelFor(), SystemPrompt, conversation);

        using var body = JsonDocument.Parse(handler.Body);
        var sent = body.RootElement.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(4, sent.Count);
        Assert.Equal("system", sent[0].GetProperty("role").GetString());
        Assert.Equal(SystemPrompt, sent[0].GetProperty("content").GetString());
        Assert.Equal("user", sent[1].GetProperty("role").GetString());
        Assert.Equal("assistant", sent[2].GetProperty("role").GetString());
        Assert.Equal("Which heater?", sent[2].GetProperty("content").GetString());
        Assert.Equal("The floor one", sent[3].GetProperty("content").GetString());
    }

    [Fact]
    public async Task CompleteJsonAsync_AsksForJsonObject()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(), SystemPrompt, [ChatMessage.User("Hi")]);

        using var body = JsonDocument.Parse(handler.Body);
        var format = body.RootElement.GetProperty("response_format");
        Assert.Equal("json_object", format.GetProperty("type").GetString());
    }

    [Fact]
    public async Task CompleteJsonAsync_SendsBearerToken_WhenTheProviderHasAKey()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(apiKey: "llm-test-key"), SystemPrompt, [ChatMessage.User("Hi")]);

        Assert.Equal("Bearer llm-test-key", handler.Authorization);
    }

    [Fact]
    public async Task CompleteJsonAsync_SendsNoAuthorization_WhenTheProviderHasNoKey()
    {
        // Ollama needs no key. An empty bearer token would only fail.
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(apiKey: null), SystemPrompt, [ChatMessage.User("Hi")]);

        Assert.Null(handler.Authorization);
    }

    [Fact]
    public async Task CompleteJsonAsync_SendsTemperature_WhenTheModelSetsOne()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(temperature: 0.3), SystemPrompt, [ChatMessage.User("Hi")]);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.Equal(0.3, body.RootElement.GetProperty("temperature").GetDouble());
    }

    [Fact]
    public async Task CompleteJsonAsync_SendsNoTemperature_WhenTheModelSetsNone()
    {
        // Some models refuse any temperature, so it is sent only when the user set one.
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(temperature: null), SystemPrompt, [ChatMessage.User("Hi")]);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.False(body.RootElement.TryGetProperty("temperature", out _));
    }

    [Fact]
    public async Task CompleteJsonAsync_SendsReasoningEffort_WhenTheModelSetsOne()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(reasoningEffort: "high"), SystemPrompt, [ChatMessage.User("Hi")]);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.Equal("high", body.RootElement.GetProperty("reasoning_effort").GetString());
    }

    [Fact]
    public async Task CompleteJsonAsync_SendsNoReasoningEffort_WhenTheModelSetsNone()
    {
        // Other servers may refuse the field, so it is sent only when the user picked a level.
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(reasoningEffort: null), SystemPrompt, [ChatMessage.User("Hi")]);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.False(body.RootElement.TryGetProperty("reasoning_effort", out _));
    }

    [Fact]
    public async Task CompleteJsonAsync_SendsServiceTier_WhenTheModelSetsASpeed()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(speed: "priority"), SystemPrompt, [ChatMessage.User("Hi")]);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.Equal("priority", body.RootElement.GetProperty("service_tier").GetString());
    }

    [Fact]
    public async Task CompleteJsonAsync_SendsNoServiceTier_WhenTheModelSetsNoSpeed()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(speed: null), SystemPrompt, [ChatMessage.User("Hi")]);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.False(body.RootElement.TryGetProperty("service_tier", out _));
    }

    [Fact]
    public async Task CompleteJsonAsync_RetryWithoutResponseFormat_KeepsReasoningEffortAndSpeed()
    {
        // The second try drops response_format only. The level and the speed the user chose still go with it.
        var route = new FakeRoute(
            (HttpStatusCode.BadRequest, "{\"error\":\"unsupported parameter: response_format\"}"),
            (HttpStatusCode.OK, ReplyJson));
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson, new Dictionary<string, FakeRoute> { [FakeLlm.Path] = route });
        var client = CreateClient(handler);

        await client.CompleteJsonAsync(ModelFor(reasoningEffort: "low", speed: "flex"), SystemPrompt, [ChatMessage.User("Hi")]);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.False(body.RootElement.TryGetProperty("response_format", out _));
        Assert.Equal("low", body.RootElement.GetProperty("reasoning_effort").GetString());
        Assert.Equal("flex", body.RootElement.GetProperty("service_tier").GetString());
    }

    [Fact]
    public async Task CompleteJsonAsync_ReturnsTheModelsContent()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        var content = await client.CompleteJsonAsync(ModelFor(), SystemPrompt, [ChatMessage.User("Hi")]);

        Assert.Equal("{\"kind\":\"questions\",\"questions\":[]}", content);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CompleteJsonAsync_Throws_WhenBaseUrlIsEmpty(string baseUrl)
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.CompleteJsonAsync(ModelFor(baseUrl: baseUrl), SystemPrompt, [ChatMessage.User("Hi")]));

        Assert.Contains("base URL", error.Message);
    }

    [Fact]
    public async Task CompleteJsonAsync_Throws_WhenModelNameIsEmpty()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson);
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.CompleteJsonAsync(ModelFor(model: string.Empty), SystemPrompt, [ChatMessage.User("Hi")]));

        Assert.Contains("model", error.Message);
    }

    [Fact]
    public async Task CompleteJsonAsync_ThrowsOperationCanceled_WhenTheModelsTimeoutPasses()
    {
        // The model never answers. Its timeout ends the call, so the caller can report it as a timeout.
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson) { NeverAnswers = true };
        var client = CreateClient(handler);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.CompleteJsonAsync(ModelFor(timeoutSeconds: 1), SystemPrompt, [ChatMessage.User("Hi")]));
    }

    [Fact]
    public async Task CompleteJsonAsync_HidesTheKey_WhenTheErrorBodyEchoesIt()
    {
        // Some servers repeat the key in a 401 body. The message reaches the panel, so the key must not be in it.
        var handler = new FakeHttpHandler(HttpStatusCode.Unauthorized, "{\"error\":\"invalid key llm-test-key\"}");
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.CompleteJsonAsync(ModelFor(apiKey: "llm-test-key"), SystemPrompt, [ChatMessage.User("Hi")]));

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.DoesNotContain("llm-test-key", error.Message);
        Assert.Contains("invalid key [key]", error.Message);
    }

    [Fact]
    public async Task CompleteJsonAsync_ThrowsWithStatusAndBody_WhenRequestFails()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.Unauthorized, "{\"error\":\"invalid key\"}");
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.CompleteJsonAsync(ModelFor(apiKey: "llm-test-key"), SystemPrompt, [ChatMessage.User("Hi")]));

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Contains("401", error.Message);
        Assert.Contains("invalid key", error.Message);
    }

    [Fact]
    public async Task CompleteJsonAsync_CutsErrorBodyTo500Characters()
    {
        var longBody = new string('x', 600);
        var handler = new FakeHttpHandler(HttpStatusCode.InternalServerError, longBody);
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.CompleteJsonAsync(ModelFor(), SystemPrompt, [ChatMessage.User("Hi")]));

        Assert.Contains(new string('x', 500), error.Message);
        Assert.DoesNotContain(new string('x', 501), error.Message);
    }

    [Theory]
    [InlineData("{\"choices\":[]}")]
    [InlineData("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":null}}]}")]
    [InlineData("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"  \"}}]}")]
    [InlineData("{}")]
    public async Task CompleteJsonAsync_ThrowsHttpFailure_WhenReplyHasNoContent(string reply)
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, reply);
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.CompleteJsonAsync(ModelFor(), SystemPrompt, [ChatMessage.User("Hi")]));

        Assert.Contains("no message content", error.Message);
    }

    [Fact]
    public async Task CompleteJsonAsync_ThrowsHttpFailure_WhenReplyIsNotJson()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "not json");
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.CompleteJsonAsync(ModelFor(), SystemPrompt, [ChatMessage.User("Hi")]));

        Assert.Contains("not JSON", error.Message);
    }

    [Fact]
    public async Task CompleteJsonAsync_RetriesWithoutResponseFormat_WhenServerRejectsIt()
    {
        // Some servers refuse response_format with a 400 that names it. One retry without it is enough.
        var route = new FakeRoute(
            (HttpStatusCode.BadRequest, "{\"error\":\"unsupported parameter: response_format\"}"),
            (HttpStatusCode.OK, ReplyJson));
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson, new Dictionary<string, FakeRoute> { [FakeLlm.Path] = route });
        var client = CreateClient(handler);

        var content = await client.CompleteJsonAsync(ModelFor(), SystemPrompt, [ChatMessage.User("Hi")]);

        Assert.Equal("{\"kind\":\"questions\",\"questions\":[]}", content);
        using var body = JsonDocument.Parse(handler.Body);
        Assert.False(body.RootElement.TryGetProperty("response_format", out _));
    }

    [Fact]
    public async Task CompleteJsonAsync_DoesNotDropResponseFormat_ForOtherBadRequests()
    {
        // A 400 that does not name response_format is a real error. Retrying without the flag would hide it.
        var route = new FakeRoute(HttpStatusCode.BadRequest, "{\"error\":\"model not found\"}");
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson, new Dictionary<string, FakeRoute> { [FakeLlm.Path] = route });
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.CompleteJsonAsync(ModelFor(), SystemPrompt, [ChatMessage.User("Hi")]));

        Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
        using var body = JsonDocument.Parse(handler.Body);
        Assert.True(body.RootElement.TryGetProperty("response_format", out _));
    }

    [Fact]
    public async Task ListModelNamesAsync_SendsTheKey_AndReturnsTheNamesSortedWithoutRepeats()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ModelsJson);
        var client = CreateClient(handler);

        var names = await client.ListModelNamesAsync(ProviderFor(apiKey: "llm-test-key"));

        Assert.Equal("GET", handler.Method);
        Assert.Equal("/v1/models", handler.Path);
        Assert.Equal("Bearer llm-test-key", handler.Authorization);
        Assert.Equal(new[] { "alpha-model", "zeta-model" }, names);
    }

    [Fact]
    public async Task ListModelNamesAsync_CutsTheListTo200Names()
    {
        var models = Enumerable.Range(1, 250).Select(number => new { id = $"model-{number:D3}" }).ToList();
        var handler = new FakeHttpHandler(HttpStatusCode.OK, JsonSerializer.Serialize(new { data = models }));
        var client = CreateClient(handler);

        var names = await client.ListModelNamesAsync(ProviderFor());

        Assert.Equal(LlmClient.MaxListedModels, names.Count);
        Assert.Equal("model-001", names[0]);
        Assert.Equal("model-200", names[^1]);
    }

    [Fact]
    public async Task ListModelNamesAsync_Throws_WhenTheServerRefuses()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.Unauthorized, "{\"error\":\"invalid key\"}");
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.ListModelNamesAsync(ProviderFor(apiKey: "llm-test-key")));

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Contains("401", error.Message);
    }

    [Fact]
    public async Task ListModelNamesAsync_HidesTheKey_WhenTheErrorBodyEchoesIt()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.Unauthorized, "{\"error\":\"invalid key llm-test-key\"}");
        var client = CreateClient(handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.ListModelNamesAsync(ProviderFor(apiKey: "llm-test-key")));

        Assert.DoesNotContain("llm-test-key", error.Message);
        Assert.Contains("invalid key [key]", error.Message);
    }

    [Fact]
    public async Task CompleteWithToolsAsync_SendsEachToolAsAFunction()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, FakeLlm.ToolReply("Done.", 1, 1));
        var client = CreateClient(handler);

        await client.CompleteWithToolsAsync(ModelFor(), SystemPrompt, [ToolChatMessage.User("Hi")], [FindTool()], CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Body);
        var tool = Assert.Single(body.RootElement.GetProperty("tools").EnumerateArray());
        Assert.Equal("function", tool.GetProperty("type").GetString());
        var function = tool.GetProperty("function");
        Assert.Equal("find_entities", function.GetProperty("name").GetString());
        Assert.Equal("Finds entities.", function.GetProperty("description").GetString());
        Assert.Equal("object", function.GetProperty("parameters").GetProperty("type").GetString());
    }

    [Fact]
    public async Task CompleteWithToolsAsync_LeavesOutTheToolsList_WhenThereAreNoTools()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, FakeLlm.ToolReply("Done.", 1, 1));
        var client = CreateClient(handler);

        await client.CompleteWithToolsAsync(ModelFor(), SystemPrompt, [ToolChatMessage.User("Hi")], [], CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.False(body.RootElement.TryGetProperty("tools", out _));
        Assert.False(body.RootElement.TryGetProperty("response_format", out _));
    }

    [Fact]
    public async Task CompleteWithToolsAsync_SendsTheSameSettingsAsCompleteJson()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, FakeLlm.ToolReply("Done.", 1, 1));
        var client = CreateClient(handler);

        await client.CompleteWithToolsAsync(
            ModelFor(model: "gpt-test", temperature: 0.2, reasoningEffort: "low", speed: "flex", apiKey: "llm-test-key"),
            SystemPrompt,
            [ToolChatMessage.User("Hi")],
            [FindTool()],
            CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Body);
        Assert.Equal("gpt-test", body.RootElement.GetProperty("model").GetString());
        Assert.Equal(0.2, body.RootElement.GetProperty("temperature").GetDouble());
        Assert.Equal("low", body.RootElement.GetProperty("reasoning_effort").GetString());
        Assert.Equal("flex", body.RootElement.GetProperty("service_tier").GetString());
        Assert.Equal("Bearer llm-test-key", handler.Authorization);
    }

    [Fact]
    public async Task CompleteWithToolsAsync_SendsTheConversation_WithCallsAndAnswersInShape()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, FakeLlm.ToolReply("Done.", 1, 1));
        var client = CreateClient(handler);
        var conversation = new List<ToolChatMessage>
        {
            ToolChatMessage.User("Look at the heater"),
            ToolChatMessage.Assistant(null, [new ToolCall("call_1", "get_states", "{\"entityIds\":[\"switch.heater\"]}")]),
            ToolChatMessage.ToolResult("call_1", "{\"state\":\"on\"}")
        };

        await client.CompleteWithToolsAsync(ModelFor(), SystemPrompt, conversation, [FindTool()], CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Body);
        var sent = body.RootElement.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(4, sent.Count);
        Assert.Equal("system", sent[0].GetProperty("role").GetString());

        // A null content is left out, and the call is written the way the API wants it.
        Assert.False(sent[2].TryGetProperty("content", out _));
        var call = Assert.Single(sent[2].GetProperty("tool_calls").EnumerateArray());
        Assert.Equal("call_1", call.GetProperty("id").GetString());
        Assert.Equal("function", call.GetProperty("type").GetString());
        Assert.Equal("get_states", call.GetProperty("function").GetProperty("name").GetString());
        Assert.Equal("{\"entityIds\":[\"switch.heater\"]}", call.GetProperty("function").GetProperty("arguments").GetString());

        Assert.Equal("tool", sent[3].GetProperty("role").GetString());
        Assert.Equal("call_1", sent[3].GetProperty("tool_call_id").GetString());
        Assert.False(sent[3].TryGetProperty("tool_calls", out _));
    }

    [Fact]
    public async Task CompleteWithToolsAsync_ReadsEachToolCallInOrder()
    {
        var reply = FakeLlm.ToolReply(null, 1, 1, ("call_1", "find_entities", "{\"query\":\"heat\"}"), ("call_2", "get_timeline", "{}"));
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.OK, reply));

        var turn = await client.CompleteWithToolsAsync(ModelFor(), SystemPrompt, [ToolChatMessage.User("Hi")], [FindTool()], CancellationToken.None);

        Assert.Null(turn.Content);
        Assert.Equal(2, turn.Calls.Count);
        Assert.Equal(new ToolCall("call_1", "find_entities", "{\"query\":\"heat\"}"), turn.Calls[0]);
        Assert.Equal(new ToolCall("call_2", "get_timeline", "{}"), turn.Calls[1]);
    }

    [Fact]
    public async Task CompleteWithToolsAsync_ReadsTheText_WhenTheModelAnswersWithoutCalls()
    {
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.OK, FakeLlm.ToolReply("The heater is fine.", 1, 1)));

        var turn = await client.CompleteWithToolsAsync(ModelFor(), SystemPrompt, [ToolChatMessage.User("Hi")], [FindTool()], CancellationToken.None);

        Assert.Equal("The heater is fine.", turn.Content);
        Assert.Empty(turn.Calls);
    }

    [Fact]
    public async Task CompleteWithToolsAsync_ReadsTheUsage()
    {
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.OK, FakeLlm.ToolReply("Done.", 120, 33)));

        var turn = await client.CompleteWithToolsAsync(ModelFor(), SystemPrompt, [ToolChatMessage.User("Hi")], [FindTool()], CancellationToken.None);

        Assert.Equal(new TokenUsage(120, 33), turn.Usage);
    }

    [Fact]
    public async Task CompleteWithToolsAsync_UsageIsNull_WhenTheProviderDoesNotReportIt()
    {
        var reply = """{"choices":[{"message":{"role":"assistant","content":"Done."}}]}""";
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.OK, reply));

        var turn = await client.CompleteWithToolsAsync(ModelFor(), SystemPrompt, [ToolChatMessage.User("Hi")], [FindTool()], CancellationToken.None);

        Assert.Null(turn.Usage);
    }

    [Theory]
    [InlineData("{\"error\":{\"message\":\"model does not support tools\"}}")]
    [InlineData("{\"error\":\"Unrecognized request argument supplied: tools\"}")]
    public async Task CompleteWithToolsAsync_ThrowsToolsNotSupported_WhenTheModelRefusesTools(string body)
    {
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.BadRequest, body));

        var error = await Assert.ThrowsAsync<ToolsNotSupportedException>(() =>
            client.CompleteWithToolsAsync(ModelFor(), SystemPrompt, [ToolChatMessage.User("Hi")], [FindTool()], CancellationToken.None));

        Assert.StartsWith("This model cannot call tools. Pick another model for the agent.", error.Message);
        Assert.EndsWith(body, error.Message);
    }

    // OpenAI's own answer for gpt-6-luna on the user's home, when the model had a reasoning level.
    [Fact]
    public async Task CompleteWithToolsAsync_AsksAgainWithReasoningNone_WhenTheServerRefusesReasoningWithTools()
    {
        const string refusal = "{\"error\":{\"message\":\"Function tools with reasoning_effort are not supported for gpt-6-luna in /v1/chat/completions.\",\"param\":\"reasoning_effort\"}}";
        var route = new FakeRoute(
            (HttpStatusCode.BadRequest, refusal),
            (HttpStatusCode.OK, FakeLlm.ToolReply("Done", 10, 5)));
        var handler = new FakeHttpHandler(HttpStatusCode.OK, ReplyJson, new Dictionary<string, FakeRoute> { [FakeLlm.Path] = route });
        var client = CreateClient(handler);

        var turn = await client.CompleteWithToolsAsync(ModelFor(reasoningEffort: "low", speed: "flex"), SystemPrompt, [ToolChatMessage.User("Hi")], [FindTool()], CancellationToken.None);

        Assert.Equal("Done", turn.Content);
        using var body = JsonDocument.Parse(handler.Body);
        Assert.Equal("none", body.RootElement.GetProperty("reasoning_effort").GetString());
        Assert.Equal("flex", body.RootElement.GetProperty("service_tier").GetString());
        Assert.True(body.RootElement.TryGetProperty("tools", out _));
    }

    [Fact]
    public async Task CompleteWithToolsAsync_KeepsABadToolSchema_AsAnHttpError()
    {
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.BadRequest, "{\"error\":\"Invalid schema for tools[0].function.parameters\"}"));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.CompleteWithToolsAsync(ModelFor(), SystemPrompt, [ToolChatMessage.User("Hi")], [FindTool()], CancellationToken.None));

        Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
    }

    [Fact]
    public async Task CompleteWithToolsAsync_KeepsOtherBadRequests_AsHttpErrors()
    {
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.BadRequest, "{\"error\":\"context length exceeded\"}"));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.CompleteWithToolsAsync(ModelFor(), SystemPrompt, [ToolChatMessage.User("Hi")], [FindTool()], CancellationToken.None));

        Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
    }

    [Fact]
    public async Task CompleteWithToolsAsync_HidesTheKey_WhenTheErrorBodyEchoesIt()
    {
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.Unauthorized, "{\"error\":\"invalid key llm-test-key\"}"));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.CompleteWithToolsAsync(ModelFor(apiKey: "llm-test-key"), SystemPrompt, [ToolChatMessage.User("Hi")], [FindTool()], CancellationToken.None));

        Assert.DoesNotContain("llm-test-key", error.Message);
        Assert.Contains("invalid key [key]", error.Message);
    }

    [Fact]
    public async Task CompleteWithToolsAsync_Throws_WhenTheReplyHasNeitherTextNorCalls()
    {
        var client = CreateClient(new FakeHttpHandler(HttpStatusCode.OK, FakeLlm.ToolReply(null, 1, 1)));

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.CompleteWithToolsAsync(ModelFor(), SystemPrompt, [ToolChatMessage.User("Hi")], [FindTool()], CancellationToken.None));
    }

    static ToolSpec FindTool()
    {
        return new ToolSpec("find_entities", "Finds entities.", JsonSerializer.SerializeToElement(new { type = "object" }));
    }

    LlmClient CreateClient(FakeHttpHandler handler)
    {
        return new LlmClient(new HttpClient(handler), Usage());
    }

    AiUsageStore Usage()
    {
        Directory.CreateDirectory(folder.Folder);
        return new AiUsageStore(TestSettings.For(folder.Folder), TimeProvider.System);
    }

    internal static ResolvedModel ModelFor(
        string baseUrl = "http://llm.test/v1",
        string? apiKey = null,
        string model = "gpt-test",
        double? temperature = null,
        int timeoutSeconds = AiProvider.DefaultTimeoutSeconds,
        string? reasoningEffort = null,
        string? speed = null)
    {
        var provider = ProviderFor(baseUrl, apiKey, timeoutSeconds);
        var aiModel = new AiModel
        {
            ProviderId = provider.Id,
            Model = model,
            Temperature = temperature,
            ReasoningEffort = reasoningEffort,
            Speed = speed
        };

        return ResolvedModel.Of(provider, aiModel);
    }

    static AiProvider ProviderFor(
        string baseUrl = "http://llm.test/v1",
        string? apiKey = null,
        int timeoutSeconds = AiProvider.DefaultTimeoutSeconds)
    {
        return new AiProvider
        {
            Name = "Test AI",
            BaseUrl = baseUrl,
            ApiKey = apiKey,
            TimeoutSeconds = timeoutSeconds
        };
    }
}
