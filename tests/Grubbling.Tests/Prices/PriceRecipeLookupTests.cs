using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Prices;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Prices;

// The learner's last try: the integration's public documentation. It is read only when the user allowed it, and every
// lookup is in the action log. The sensor is a Nord Pool one, so its integration domain is known to the learner.
public sealed class PriceRecipeLookupTests
{
    const string DocumentationPath = "/integrations/nordpool/";
    const string DocumentationNote = "Learned with help from the integration's documentation.";

    [Fact]
    public async Task Learn_PassesOnTheFirstTry_AndNoLookupHappens()
    {
        await using var app = CreateApp();
        await AllowLookupAsync(app, true);
        app.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.NordPoolService));

        var learned = await LearnAsync(app);

        Assert.Null(learned.Preview.Note);
        Assert.Empty(app.DocumentationHandler.Calls);
        Assert.DoesNotContain(await LogMessagesAsync(app), message => message.StartsWith("Looked up", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TwoBadAnswers_WithTheSettingOff_DoNotLookUp_AndFailWithoutMentioningIt()
    {
        await using var app = CreateApp();
        app.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", "still not json"));

        var error = await Assert.ThrowsAsync<RecipeLearnFailedException>(() => LearnAsync(app));

        Assert.Equal(2, app.LlmHandler.Calls.Count);
        Assert.Empty(app.DocumentationHandler.Calls);
        Assert.DoesNotContain("lookup", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TwoBadAnswers_WithTheSettingOn_ReadTheDocumentation_AndTheThirdTryPasses()
    {
        await using var app = CreateApp();
        await AllowLookupAsync(app, true);
        app.DocumentationRoutes[DocumentationPath] = new FakeRoute(
            HttpStatusCode.OK,
            "<html><script>var hidden = 1;</script><body><p>Prices come from the sensor attributes in SEK per kWh.</p></body></html>");
        app.LlmRoutes[FakeLlm.Path] = new FakeRoute(
            HttpStatusCode.OK,
            FakeLlm.Completions("not json", "still not json", LearnReplies.NordPoolService));

        var learned = await LearnAsync(app);

        Assert.Single(app.DocumentationHandler.Calls);
        Assert.Equal($"GET {DocumentationPath}", app.DocumentationHandler.Calls[0]);
        Assert.Equal(3, app.LlmHandler.Calls.Count);
        Assert.Contains("Documentation of the integration:", app.LlmHandler.Body);
        Assert.Contains("Prices come from the sensor attributes in SEK per kWh.", app.LlmHandler.Body);
        Assert.DoesNotContain("hidden", app.LlmHandler.Body);
        Assert.Equal(DocumentationNote, learned.Preview.Note);
        Assert.Contains("Looked up the documentation of nordpool online to learn the price sensor.", await LogMessagesAsync(app));
    }

    [Fact]
    public async Task TwoBadAnswers_WithTheSettingOn_AndTheLookupFails_SayItAndLogIt()
    {
        // No page is routed, so home-assistant.io answers not found, as it does for an integration without a page.
        await using var app = CreateApp();
        await AllowLookupAsync(app, true);
        app.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", "still not json", LearnReplies.NordPoolService));

        var error = await Assert.ThrowsAsync<RecipeLearnFailedException>(() => LearnAsync(app));

        var messages = await LogMessagesAsync(app);
        Assert.Equal(2, app.LlmHandler.Calls.Count);
        Assert.Contains("The online lookup of the documentation failed too: the page answered 404.", error.Message);
        Assert.Contains("The online lookup of the documentation of nordpool failed: the page answered 404.", messages);
        Assert.DoesNotContain(messages, message => message.StartsWith("Looked up", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TwoBadAnswers_WithTheSettingOn_AndThePageRedirects_CountAsAFailedLookup()
    {
        // The page answers with a redirect. The client does not follow it, so the redirect is a failed lookup.
        await using var app = CreateApp();
        await AllowLookupAsync(app, true);
        app.DocumentationRoutes[DocumentationPath] = new FakeRoute(HttpStatusCode.Redirect, string.Empty);
        app.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", "still not json", LearnReplies.NordPoolService));

        var error = await Assert.ThrowsAsync<RecipeLearnFailedException>(() => LearnAsync(app));

        Assert.Equal(2, app.LlmHandler.Calls.Count);
        Assert.Contains("the page answered 302", error.Message);
    }

    [Fact]
    public async Task TwoBadAnswers_WithTheSettingOn_AndThePageIsTooLarge_CountAsAFailedLookup()
    {
        // Two million characters of ASCII are two million bytes, one more than the refused size. The page is not read.
        await using var app = CreateApp();
        await AllowLookupAsync(app, true);
        app.DocumentationRoutes[DocumentationPath] = new FakeRoute(HttpStatusCode.OK, new string('a', 2_000_001));
        app.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", "still not json", LearnReplies.NordPoolService));

        var error = await Assert.ThrowsAsync<RecipeLearnFailedException>(() => LearnAsync(app));

        Assert.Equal(2, app.LlmHandler.Calls.Count);
        Assert.Contains("the page is too large", error.Message);
    }

    [Fact]
    public async Task ADomainWithACharacterThatIsNotAllowed_IsNeverLookedUp()
    {
        // The slash would send the lookup to another address, so the domain is refused before any request is made.
        await using var app = CreateApp("nord/pool");
        await AllowLookupAsync(app, true);
        app.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", "still not json"));

        var error = await Assert.ThrowsAsync<RecipeLearnFailedException>(() => LearnAsync(app));

        Assert.Empty(app.DocumentationHandler.Calls);
        Assert.DoesNotContain("lookup", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    static GrubblingAppFactory CreateApp(string integrationDomain = "nordpool")
    {
        var fake = new NordPoolFake { IntegrationDomain = integrationDomain };
        fake.PricesByDate["2026-11-06"] = Enumerable.Repeat(900m, 24).ToArray();
        fake.PricesByDate["2026-11-07"] = Enumerable.Repeat(1100m, 24).ToArray();

        return new GrubblingAppFactory(HttpStatusCode.OK, "[]", null)
        {
            HomeAnswer = fake.Answer,
            Time = new ManualTimeProvider(PlannerRig.NowUtc)
        };
    }

    static Task AllowLookupAsync(GrubblingAppFactory app, bool allow)
    {
        return app.Services.GetRequiredService<HomeStore>().SetAllowOnlineLookupAsync(allow);
    }

    static async Task<LearnResult> LearnAsync(GrubblingAppFactory app)
    {
        var model = await app.Services.GetRequiredService<ProviderStore>().GetForJobAsync(AiJob.Learn)
            ?? throw new InvalidOperationException("No learning model.");

        return await app.Services.GetRequiredService<PriceRecipeLearner>().LearnAsync(model, NordPoolFake.Sensor);
    }

    static async Task<List<string>> LogMessagesAsync(GrubblingAppFactory app)
    {
        var entries = await app.Services.GetRequiredService<ActionLog>().ListAsync(ActionLog.MaxEntries);
        return entries.Select(entry => entry.Message).ToList();
    }
}
