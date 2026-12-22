using System.Net;
using Grubbling.Llm;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Llm;

// The daily limit on what the AI may cost. Each call here uses 1 million tokens in, at 2 per million.
public sealed class AiLimitTests : IDisposable
{
    const string Reply = """{"choices":[{"message":{"role":"assistant","content":"{}"}}],"usage":{"prompt_tokens":1000000,"completion_tokens":0}}""";

    readonly TempDirectory folder = new();
    readonly ManualTimeProvider time = new(new DateTimeOffset(2026, 11, 6, 10, 0, 0, TimeSpan.Zero));
    readonly FakeHttpHandler handler = new(HttpStatusCode.OK, Reply);
    readonly GrubblingSettings settings;
    readonly AiUsageStore usage;
    readonly ProviderStore providers;

    public AiLimitTests()
    {
        settings = TestSettings.For(folder.Folder);
        usage = new AiUsageStore(settings, time);
        providers = new ProviderStore(settings);
    }

    public void Dispose()
    {
        folder.Dispose();
    }

    [Fact]
    public async Task WhenTheLimitIsReached_NoMoreCallsAreSent_AndTheMessageSaysWhy()
    {
        settings.AiDailyLimit = 3m;
        var model = await ModelAsync(priceIn: 2m);
        await AskAsync(model);
        await AskAsync(model);

        var error = await Assert.ThrowsAsync<AiLimitException>(() => AskAsync(model));

        Assert.Contains("limit of 3 for today", error.Message);
        Assert.Equal(2, handler.Calls.Count);
        Assert.Equal(2, Assert.Single(await usage.LoadAsync()).Calls);
    }

    [Fact]
    public async Task TheNextDay_CallsAreSentAgain()
    {
        settings.AiDailyLimit = 1m;
        var model = await ModelAsync(priceIn: 2m);
        await AskAsync(model);
        time.Now = time.Now.AddDays(1);

        await AskAsync(model);

        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task WithoutALimit_NothingIsStopped()
    {
        var model = await ModelAsync(priceIn: 2m);

        await AskAsync(model);
        await AskAsync(model);

        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task AModelWithoutAPrice_IsNotCounted()
    {
        settings.AiDailyLimit = 1m;
        var model = await ModelAsync(priceIn: null);

        await AskAsync(model);
        await AskAsync(model);

        Assert.Equal(2, handler.Calls.Count);
    }

    async Task<ResolvedModel> ModelAsync(decimal? priceIn)
    {
        var provider = await providers.AddAsync(new ProviderForm("Test AI", "http://llm.test/v1", "key", null));
        var model = await providers.AddModelAsync(provider.Id, new ModelForm("test-model", null, null, null, priceIn, priceIn));
        return (await providers.ResolveAsync(model.Id))!;
    }

    Task<string> AskAsync(ResolvedModel model)
    {
        var limit = new AiLimit(settings, usage, providers, time);
        var client = new LlmClient(new HttpClient(handler), usage, limit);
        return client.CompleteJsonAsync(model, "system", [ChatMessage.User("Hi")]);
    }
}
