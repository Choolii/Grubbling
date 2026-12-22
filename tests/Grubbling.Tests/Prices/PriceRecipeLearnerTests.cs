using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Prices;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PriceFixtures;

namespace Grubbling.Tests.Prices;

// The learner with a fake AI. A recipe is used only after it passes the proof, and a failed proof gets one retry with the reason.
public sealed class PriceRecipeLearnerTests
{
    [Fact]
    public async Task Learn_PassesAGoodRecipe_AndGivesThePreview()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.Lists("1")));

        var learned = await Learn(rig);

        Assert.Equal(48, learned.Preview.SlotCount);
        Assert.Equal(0.90m, learned.Preview.NowPrice);
        Assert.True(learned.Preview.Matches);
        Assert.Equal("Today's and tomorrow's prices from raw_today and raw_tomorrow.", learned.Recipe.Description);
    }

    [Fact]
    public async Task Learn_RetriesOnce_WithTheReason_WhenTheFirstRecipeIsOff1000Times()
    {
        // The list is per MWh, so the first recipe with factor 1 gives prices in the thousands. The retry is told why.
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(900m), PlannerRig.Day(1200m));
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.Lists("1"), LearnReplies.Lists("0.001")));

        var learned = await Learn(rig);

        Assert.Equal(0.001m, learned.Recipe.Factor);
        Assert.Equal(0.90m, learned.Preview.NowPrice);
        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
        Assert.Contains("Your answer could not be used: the sensor says 0.90 but the price is 900, about 1000 times as much", rig.App.LlmHandler.Body);
        Assert.Contains("Factor", rig.App.LlmHandler.Body);
    }

    [Fact]
    public async Task Learn_GivesUp_AfterTwoBadAnswers_AndSavesNothing()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", "still not json"));

        await Assert.ThrowsAsync<RecipeLearnFailedException>(() => Learn(rig));

        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
        var home = await rig.Get<Grubbling.HomeModel.HomeStore>().LoadAsync();
        Assert.Null(home.PriceRecipe);
    }

    [Fact]
    public async Task Learn_RefusesAServiceTheIntegrationDoesNotOffer()
    {
        // The sensor has no integration in this home, so no service is allowed. A recipe that calls one is refused.
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.OtherService, LearnReplies.OtherService));

        var error = await Assert.ThrowsAsync<RecipeLearnFailedException>(() => Learn(rig));

        Assert.Contains("light.turn_on is not a service of this sensor's integration", error.Message);
    }

    [Fact]
    public async Task Learn_ReadsThePricesFromTheNordPoolService_AndProvesThem()
    {
        // The official Nord Pool integration keeps no price lists. Its service answers with the prices, in MWh.
        var fake = new NordPoolFake();
        fake.PricesByDate["2026-11-06"] = Enumerable.Repeat(900m, 24).ToArray();
        fake.PricesByDate["2026-11-07"] = Enumerable.Repeat(1100m, 24).ToArray();
        await using var app = new GrubblingAppFactory(HttpStatusCode.OK, "[]", null)
        {
            HomeAnswer = fake.Answer,
            Time = new ManualTimeProvider(PlannerRig.NowUtc)
        };
        app.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.NordPoolService));
        var model = await app.Services.GetRequiredService<ProviderStore>().GetForJobAsync(AiJob.Learn)
            ?? throw new InvalidOperationException("No learning model.");

        var learned = await app.Services.GetRequiredService<PriceRecipeLearner>()
            .LearnAsync(model, NordPoolFake.Sensor);

        Assert.Equal(48, learned.Preview.SlotCount);
        Assert.Equal(0.90m, learned.Preview.NowPrice);
        Assert.True(learned.Preview.Matches);
    }

    [Fact]
    public async Task Learn_UsesTheLearningModel_WhenOneIsSet()
    {
        var fake = new NordPoolFake();
        fake.PricesByDate["2026-11-06"] = Enumerable.Repeat(900m, 24).ToArray();
        fake.PricesByDate["2026-11-07"] = Enumerable.Repeat(1100m, 24).ToArray();
        await using var app = new GrubblingAppFactory(HttpStatusCode.OK, "[]", null)
        {
            HomeAnswer = fake.Answer,
            Time = new ManualTimeProvider(PlannerRig.NowUtc)
        };
        app.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.NordPoolService));
        var store = app.Services.GetRequiredService<ProviderStore>();
        var learning = await store.AddProviderWithModelAsync("Learner", "http://learn.test/v1", "learn-model");
        var draft = await store.GetForJobAsync(AiJob.Draft);
        await store.SetJobsAsync(draft!.Id, learning.Id);
        var model = await store.GetForJobAsync(AiJob.Learn);

        await app.Services.GetRequiredService<PriceRecipeLearner>().LearnAsync(model!, NordPoolFake.Sensor);

        Assert.Contains("\"model\":\"learn-model\"", app.LlmHandler.Body);
        Assert.DoesNotContain("\"model\":\"test-model\"", app.LlmHandler.Body);
    }

    static async Task<LearnResult> Learn(PlannerRig rig)
    {
        var model = await rig.Get<ProviderStore>().GetForJobAsync(AiJob.Learn)
            ?? throw new InvalidOperationException("No learning model.");

        return await rig.Get<PriceRecipeLearner>().LearnAsync(model, PlannerRig.Sensor);
    }
}
