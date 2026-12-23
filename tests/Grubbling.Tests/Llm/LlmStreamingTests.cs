using System.Net;
using System.Text;
using Grubbling.Llm;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Llm;

// A reply that comes piece by piece: the text is passed on as it comes, and the whole reply is the same as one that was not streamed.
public sealed class LlmStreamingTests : IDisposable
{
    readonly TempDirectory folder = new();

    public void Dispose()
    {
        folder.Dispose();
    }

    [Fact]
    public async Task Text_IsPassedOnPieceByPiece_AndReturnedWhole()
    {
        List<string> pieces = [];
        var turn = await AskAsync(pieces.Add, Stream(
            """{"choices":[{"delta":{"role":"assistant","content":""}}]}""",
            """{"choices":[{"delta":{"content":"The floor "}}]}""",
            """{"choices":[{"delta":{"content":"is off."}}]}""",
            """{"choices":[{"delta":{},"finish_reason":"stop"}]}""",
            """{"choices":[],"usage":{"prompt_tokens":12,"completion_tokens":3}}""",
            "[DONE]"));

        Assert.Equal(["The floor ", "is off."], pieces);
        Assert.Equal("The floor is off.", turn.Content);
        Assert.Empty(turn.Calls);
        Assert.Equal(new TokenUsage(12, 3), turn.Usage);
    }

    [Fact]
    public async Task ToolCalls_ArePutTogetherFromTheirPieces()
    {
        var turn = await AskAsync(_ => { }, Stream(
            """{"choices":[{"delta":{"tool_calls":[{"index":0,"id":"a","function":{"name":"get_states","arguments":""}}]}}]}""",
            """{"choices":[{"delta":{"tool_calls":[{"index":0,"function":{"arguments":"{\"x\":"}}]}}]}""",
            """{"choices":[{"delta":{"tool_calls":[{"index":0,"function":{"arguments":"1}"}}]}}]}""",
            """{"choices":[{"delta":{"tool_calls":[{"index":1,"id":"b","function":{"name":"get_prices"}}]}}]}""",
            """{"choices":[{"delta":{},"finish_reason":"tool_calls"}]}"""));

        Assert.Equal([new ToolCall("a", "get_states", "{\"x\":1}"), new ToolCall("b", "get_prices", "{}")], turn.Calls);
        Assert.Null(turn.Content);
    }

    // Some servers send each call whole, all with the same index.
    [Fact]
    public async Task ToolCalls_WithTheSameIndex_AreKeptApartByTheirIds()
    {
        var turn = await AskAsync(_ => { }, Stream(
            """{"choices":[{"delta":{"tool_calls":[{"index":0,"id":"a","function":{"name":"get_states","arguments":"{}"}}]}}]}""",
            """{"choices":[{"delta":{"tool_calls":[{"index":0,"id":"b","function":{"name":"get_prices","arguments":"{}"}}]}}]}""",
            "[DONE]"));

        Assert.Equal(["get_states", "get_prices"], turn.Calls.Select(call => call.Name));
    }

    [Fact]
    public async Task AStreamThatBreaksOff_IsAnError()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() => AskAsync(_ => { }, Stream(
            """{"choices":[{"delta":{"content":"The floor "}}]}""")));
    }

    [Fact]
    public async Task AnErrorInTheStream_IsReported()
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => AskAsync(_ => { }, Stream(
            """{"error":{"message":"The model is overloaded."}}""")));

        Assert.Contains("overloaded", error.Message);
    }

    [Fact]
    public async Task AServerThatRefusesToStream_IsAskedForAWholeReply()
    {
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "{}", new()
        {
            [FakeLlm.Path] = new FakeRoute(
                (HttpStatusCode.BadRequest, """{"error":"stream is not supported"}"""),
                (HttpStatusCode.OK, FakeLlm.ToolReply("Hello.", 1, 1)))
        });

        var turn = await AskAsync(_ => { }, handler);

        Assert.Equal("Hello.", turn.Content);
        Assert.Contains("\"stream\":true", handler.Bodies[0]);
        Assert.DoesNotContain("stream", handler.Bodies[1]);
    }

    Task<ToolTurn> AskAsync(Action<string> onText, HttpMessageHandler handler)
    {
        var usage = new AiUsageStore(TestSettings.For(folder.Folder), TimeProvider.System);
        var client = new LlmClient(new HttpClient(handler), usage);
        var model = LlmClientTests.ModelFor();
        return client.CompleteWithToolsAsync(model, "You help.", [ToolChatMessage.User("Hi")], [], CancellationToken.None, onText);
    }

    static StreamHandler Stream(params string[] pieces)
    {
        return new StreamHandler(string.Concat(pieces.Select(piece => $"data: {piece}\n\n")));
    }

    // Answers with a stream of events, the way a chat API does.
    sealed class StreamHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "text/event-stream")
            });
        }
    }
}
