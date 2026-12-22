using System.Net;
using Grubbling.Llm;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Llm;

// Every AI call is counted per day, use and model, failed or not, with the tokens the provider says it used.
public sealed class AiUsageTests : IDisposable
{
    const string ReplyWithUsage = """{"choices":[{"message":{"role":"assistant","content":"{}"}}],"usage":{"prompt_tokens":120,"completion_tokens":30}}""";

    readonly TempDirectory folder = new();

    public void Dispose()
    {
        folder.Dispose();
    }

    [Fact]
    public async Task AGoodCall_IsCounted_WithItsTokens()
    {
        var store = Store();
        var client = new LlmClient(new HttpClient(new FakeHttpHandler(HttpStatusCode.OK, ReplyWithUsage)), store);

        await client.CompleteJsonAsync(Model("Plan"), "system", [ChatMessage.User("Hi")]);
        await client.CompleteJsonAsync(Model("Plan"), "system", [ChatMessage.User("Hi")]);

        var row = Assert.Single(await store.LoadAsync());
        Assert.Equal("Plan", row.Use);
        Assert.Equal("m1", row.ModelId);
        Assert.Equal("gpt-test", row.ModelName);
        Assert.Equal(2, row.Calls);
        Assert.Equal(0, row.Failed);
        Assert.Equal(240, row.PromptTokens);
        Assert.Equal(60, row.CompletionTokens);
    }

    [Fact]
    public async Task AFailedCall_IsCountedAsFailed()
    {
        var store = Store();
        var client = new LlmClient(new HttpClient(new FakeHttpHandler(HttpStatusCode.InternalServerError, "{}")), store);

        await Assert.ThrowsAnyAsync<Exception>(() => client.CompleteJsonAsync(Model("Draft"), "system", [ChatMessage.User("Hi")]));

        var row = Assert.Single(await store.LoadAsync());
        Assert.Equal(1, row.Calls);
        Assert.Equal(1, row.Failed);
        Assert.Equal(0, row.PromptTokens);
    }

    [Fact]
    public async Task ACallTheCallerCancelled_IsNotCounted()
    {
        var store = Store();
        var client = new LlmClient(new HttpClient(new CancellingHandler()), store);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.CompleteJsonAsync(Model("Plan"), "system", [ChatMessage.User("Hi")], cancelled.Token));

        Assert.Empty(await store.LoadAsync());
    }

    [Fact]
    public async Task EachUse_GetsItsOwnRow()
    {
        var store = Store();
        var client = new LlmClient(new HttpClient(new FakeHttpHandler(HttpStatusCode.OK, ReplyWithUsage)), store);

        await client.CompleteJsonAsync(Model("Plan"), "system", [ChatMessage.User("Hi")]);
        await client.CompleteJsonAsync(Model(AiUses.Agent), "system", [ChatMessage.User("Hi")]);

        var rows = await store.LoadAsync();
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, row => row.Use == AiUses.Agent);
    }

    [Fact]
    public async Task AnAgentsCalls_KeepTheAgent()
    {
        var store = Store();
        var client = new LlmClient(new HttpClient(new FakeHttpHandler(HttpStatusCode.OK, ReplyWithUsage)), store);

        await client.CompleteJsonAsync(Model(AiUses.Agent) with { AgentId = "a1", AgentName = "Heat model" }, "system", [ChatMessage.User("Hi")]);
        await client.CompleteJsonAsync(Model(AiUses.Agent) with { AgentId = "a2", AgentName = "Home layout" }, "system", [ChatMessage.User("Hi")]);

        var rows = await store.LoadAsync();
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, row => row.AgentId == "a1" && row.AgentName == "Heat model");
    }

    AiUsageStore Store()
    {
        Directory.CreateDirectory(folder.Folder);
        return new AiUsageStore(TestSettings.For(folder.Folder), TimeProvider.System);
    }

    static ResolvedModel Model(string use)
    {
        var model = new ResolvedModel("m1", "Test AI", "http://llm.test/v1", null, 30, "gpt-test", null, null, null);
        return model with { Use = use };
    }

    // Throws as a real handler does when the caller has cancelled.
    sealed class CancellingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
