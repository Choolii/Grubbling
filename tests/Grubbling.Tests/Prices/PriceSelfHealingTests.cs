using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PriceFixtures;

namespace Grubbling.Tests.Prices;

// The daily part: a recipe that stops reading today's prices is learned again by itself, at most once a day. An outage
// is not a changed format, and a failing AI never stops planning.
public sealed class PriceSelfHealingTests
{
    // Reads a prices attribute that the sensor does not have, so today's prices come out empty.
    static readonly PriceRecipe BrokenRecipe = ListRecipe(ListPart("prices_old", "start", "end", "value"));

    [Fact]
    public async Task BrokenRecipe_IsLearnedAgain_KeepsTheOldOne_AndWritesOneLogEntry()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        await SetBrokenRecipe(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.Lists("1")));

        await PlanPass(rig);

        var home = await rig.Get<HomeStore>().LoadAsync();
        Assert.Equal("raw_today", home.PriceRecipe?.ObjectList?.Lists[0].Attribute);
        Assert.Equal("prices_old", home.PreviousRecipe?.ObjectList?.Lists[0].Attribute);
        var entry = Assert.Single(await EntriesOfKind(rig, LogKinds.Learned));
        Assert.StartsWith("The price sensor changed, so Grubbling learned it again: Today's and tomorrow's prices", entry.Message);
        Assert.Equal("Price reading updated", rig.Get<PriceNotices>().Current?.Text);
    }

    // The learned sensor is written down with what it reads: the description, the shape, and that no documentation was needed.
    [Fact]
    public async Task ALearnedSensor_LogsItsDescriptionShapeAndWhetherTheDocumentationHelped()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        await SetBrokenRecipe(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.Lists("1")));

        await PlanPass(rig);

        var entry = Assert.Single(await EntriesOfKind(rig, LogKinds.Learned));
        Assert.Contains(entry.Details!, detail => detail.Label == "Description" && detail.Value.Length > 0);
        Assert.Contains(new LogDetail("Shape", PriceShapes.ObjectList), entry.Details!);
        Assert.Contains(new LogDetail("Documentation", "not needed"), entry.Details!);
    }

    [Fact]
    public async Task FailedRelearn_WritesOneWarningADay_AndDoesNotAskAgainThatDay()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        await SetBrokenRecipe(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", "still not json"));

        await PlanPass(rig);
        await PlanPass(rig);

        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
        Assert.Single(await EntriesOfKind(rig, LogKinds.Warning));
        Assert.Equal("Could not read today's prices", rig.Get<PriceNotices>().Current?.Text);
    }

    [Fact]
    public async Task UnavailableSensor_IsWaitedFor_NotRelearned()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        await SetBrokenRecipe(rig);
        rig.SetSensorState("unavailable");
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.Lists("1")));

        await PlanPass(rig);

        Assert.Empty(rig.App.LlmHandler.Calls);
        Assert.Empty(await EntriesOfKind(rig, LogKinds.Learned));
    }

    [Fact]
    public async Task ASensorThatLagsAtASlotChange_IsNotBroken()
    {
        // The price now is 0.10, and the sensor still says 0.90 because it updates a little later. The prices are fine,
        // so the recipe is not broken: no AI call, no warning.
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m, (11, 0.10m), (19, 0.10m), (20, 0.10m)), PlannerRig.Day(1.20m));

        await PlanPass(rig);

        Assert.Empty(rig.App.LlmHandler.Calls);
        Assert.Empty(await EntriesOfKind(rig, LogKinds.Warning));
    }

    [Fact]
    public async Task HealthyPrices_ClearTheWarning()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        await SetBrokenRecipe(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", "still not json"));
        await PlanPass(rig);
        Assert.NotNull(rig.Get<PriceNotices>().Current);

        // The user puts the default recipe back, and today's prices read again.
        await rig.Get<HomeStore>().SetPriceSensorAsync(PlannerRig.Sensor, null);
        await PlanPass(rig);

        Assert.Null(rig.Get<PriceNotices>().Current);
    }

    [Fact]
    public async Task AFailingAi_DoesNotStopPlanning()
    {
        // Tomorrow's prices are out and today's are not, so the goal can still be planned, while today's read is broken.
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(null, PlannerRig.Day(1.20m));
        await rig.SaveGoalAsync();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.InternalServerError, "{\"error\":\"down\"}");

        await PlanPass(rig);

        Assert.Single(await rig.PlanLogAsync());
        Assert.Single(await EntriesOfKind(rig, LogKinds.Warning));
    }

    [Fact]
    public async Task AnOutageOfThePriceService_IsNotTakenForAChangedFormat()
    {
        // Home Assistant cannot answer the template, so the read fails. A new recipe cannot fix that, so nothing is learned.
        var fake = new NordPoolFake { TemplateFails = true };
        await using var app = new GrubblingAppFactory(HttpStatusCode.OK, "[]", null)
        {
            HomeAnswer = fake.Answer,
            Time = new ManualTimeProvider(PlannerRig.NowUtc)
        };
        PlannerRig.MarkYesterdayReviewed(app, PlannerRig.NowUtc);
        await app.Services.GetRequiredService<HomeStore>()
            .SetPriceSensorAsync(NordPoolFake.Sensor, ParseRecipe(LearnReplies.NordPoolService));
        app.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.NordPoolService));

        await app.Services.GetRequiredService<PlannerService>().PlanDueAsync();

        Assert.Empty(app.LlmHandler.Calls);
        var entries = await app.Services.GetRequiredService<ActionLog>().ListAsync(ActionLog.MaxEntries);
        Assert.DoesNotContain(entries, entry => entry.Kind == LogKinds.Learned || entry.Kind == LogKinds.Warning);
    }

    [Fact]
    public async Task ANewAttributeWithTomorrowsPrices_IsLearned_AndKept_Once()
    {
        // The recipe was learned in the morning, before raw_tomorrow was there. Now it is, and tomorrow is not read.
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        await SetRecipe(rig, TodayOnlyRecipe(seen: ["friendly_name", "unit_of_measurement", "raw_today"]));
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.Lists("1")));

        await PlanPass(rig);
        await PlanPass(rig);

        Assert.Single(rig.App.LlmHandler.Calls);
        var recipe = (await rig.Get<HomeStore>().LoadAsync()).PriceRecipe;
        Assert.Equal(2, recipe?.ObjectList?.Lists.Count);
        Assert.Contains("raw_tomorrow", recipe?.SeenAttributes ?? []);
        var entry = Assert.Single(await EntriesOfKind(rig, LogKinds.Learned));
        Assert.StartsWith("Tomorrow's prices showed up on the price sensor, so Grubbling learned it again", entry.Message);
    }

    [Fact]
    public async Task ARelearnThatStillHasNoTomorrow_IsNotKept_AndNotAskedAgain()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        await SetRecipe(rig, TodayOnlyRecipe(seen: ["friendly_name", "unit_of_measurement", "raw_today"]));
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(TodayOnlyReply));

        await PlanPass(rig);
        await PlanPass(rig);

        Assert.Single(rig.App.LlmHandler.Calls);
        var recipe = (await rig.Get<HomeStore>().LoadAsync()).PriceRecipe;
        Assert.Equal(["friendly_name", "unit_of_measurement", "raw_today"], recipe?.SeenAttributes);
        Assert.Empty(await EntriesOfKind(rig, LogKinds.Learned));
    }

    [Fact]
    public async Task ARecipeThatDoesNotSayWhatItSaw_IsNotLearnedForTomorrow()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        await SetRecipe(rig, TodayOnlyRecipe(seen: null));

        await PlanPass(rig);

        Assert.Empty(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task ARecipeThatReadsTomorrow_IsNotLearnedAgain_ForNewNames()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        var recipe = ParseRecipe(LearnReplies.Lists("1"));
        recipe.SeenAttributes = [];
        await SetRecipe(rig, recipe);

        await PlanPass(rig);

        Assert.Empty(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public void TomorrowLearning_TriesEachNewNameOnce_AndAtMostThreeTimesADay()
    {
        var notices = new PriceNotices();

        Assert.True(notices.TryMarkTomorrowLearning(Friday, ["a"]));
        Assert.False(notices.TryMarkTomorrowLearning(Friday, ["a"]));
        Assert.True(notices.TryMarkTomorrowLearning(Friday, ["a", "b"]));
        Assert.True(notices.TryMarkTomorrowLearning(Friday, ["c"]));
        Assert.False(notices.TryMarkTomorrowLearning(Friday, ["d"]));

        // A new day has tries again. "d" was not tried, because the day was out of tries.
        Assert.True(notices.TryMarkTomorrowLearning(Friday.AddDays(1), ["d"]));
    }

    const string TodayOnlyReply = """
        {"shape":"objectList","description":"Today's prices from raw_today.","unit":"SEK/kWh","factor":1,"objectList":{"lists":[{"attribute":"raw_today","fields":{"startField":"start","endField":"end","priceField":"value","slotMinutes":60}}]}}
        """;

    static PriceRecipe TodayOnlyRecipe(List<string>? seen)
    {
        var recipe = ListRecipe(ListPart("raw_today", "start", "end", "value"));
        recipe.SeenAttributes = seen;
        return recipe;
    }

    static async Task SetRecipe(PlannerRig rig, PriceRecipe recipe)
    {
        await rig.Get<HomeStore>().SetPriceSensorAsync(PlannerRig.Sensor, recipe);
    }

    [Fact]
    public async Task ALearnedRecipe_IsNotSaved_WhenTheSensorChangedMeanwhile()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        var store = rig.Get<HomeStore>();

        var replaced = await store.ReplacePriceRecipeAsync("sensor.someone_else", PriceRecipe.Default());

        Assert.False(replaced);
        Assert.Null((await store.LoadAsync()).PriceRecipe);
    }

    static async Task SetBrokenRecipe(PlannerRig rig)
    {
        await rig.Get<HomeStore>().SetPriceSensorAsync(PlannerRig.Sensor, BrokenRecipe);
    }

    static Task PlanPass(PlannerRig rig)
    {
        return rig.Get<PlannerService>().PlanDueAsync();
    }

    static async Task<List<LogEntry>> EntriesOfKind(PlannerRig rig, string kind)
    {
        var entries = await rig.Get<ActionLog>().ListAsync(ActionLog.MaxEntries);
        return entries.Where(entry => entry.Kind == kind).ToList();
    }

    static PriceRecipe ParseRecipe(string json)
    {
        return System.Text.Json.JsonSerializer.Deserialize<PriceRecipe>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("The test recipe is empty.");
    }
}
