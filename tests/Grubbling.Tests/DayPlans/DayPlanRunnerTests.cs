using System.Net;
using Grubbling.Agents;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The day plan with the planner's clock, a fake Home Assistant and a fake AI. Each test makes the plan the way the
// planner does, then reads what was stored and logged.
public sealed class DayPlanRunnerTests
{
    const string HeatPump = "climate.heat_pump";
    const string Guard = "sensor.vardagsrum";

    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    const string HomeStates = """
        [
          {"entity_id":"climate.heat_pump","state":"heat","attributes":{"friendly_name":"Heat pump","temperature":20,"current_temperature":20.4,"min_temp":5,"max_temp":30}},
          {"entity_id":"sensor.vardagsrum","state":"20.8","attributes":{"friendly_name":"Living room","device_class":"temperature","unit_of_measurement":"°C"}},
          {"entity_id":"sensor.ute","state":"-2.5","attributes":{"friendly_name":"Outdoor temperature","device_class":"temperature","unit_of_measurement":"°C"}}
        ]
        """;

    [Fact]
    public async Task AGoodAnswer_IsStored_AndLogged()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));

        await RunAsync(rig);

        var plan = await Store(rig).LoadAsync();
        Assert.NotNull(plan);
        Assert.True(plan.FromAi);
        Assert.Equal("First plan", plan.Trigger);
        Assert.Equal("Expensive at noon.", plan.Outlook);
        Assert.Contains("test-model", plan.ModelName);
        var step = Assert.Single(plan.Steps);
        Assert.Equal(HeatPump, step.EntityId);
        Assert.Equal(PlannerRig.Utc(6, 11), step.StartUtc);
        Assert.Equal(PlannerRig.Utc(6, 12), step.EndUtc);
        Assert.Equal(18m, step.Value);

        var entry = Assert.Single(await DayPlanLogAsync(rig));
        Assert.Equal("Expensive at noon.", entry.Message);
        Assert.Equal(PlannerRig.Utc(6, 11), Assert.Single(entry.Blocks!).StartUtc);
        var detail = Assert.Single(entry.Details!);
        Assert.Equal("12:00–13:00", detail.Label);
        Assert.Equal("18 °C — Most expensive stretch of the day", detail.Value);
    }

    [Fact]
    public async Task AStrickenStep_IsShownAsStruck_AndTheRestIsKept()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        var id = instruction.Id;
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(
            $$"""{"outlook":"Two stretches.","steps":[{"instructionId":"{{id}}","date":"2026-11-06","start":"12:00","end":"13:00","value":18,"reason":"Dear"},{"instructionId":"{{id}}","date":"2026-11-06","start":"14:00","end":"15:00","value":25,"reason":"Dearer"}],"watch":[]}"""));

        await RunAsync(rig);

        var plan = await Store(rig).LoadAsync();
        Assert.Single(plan!.Steps);
        var strike = Assert.Single(plan.Struck);
        Assert.Equal("25 °C is outside 17–21 °C.", strike.Reason);
        var entry = Assert.Single(await DayPlanLogAsync(rig));
        Assert.Contains(entry.Details!, detail => detail.Label == "Struck" && detail.Value.EndsWith("25 °C is outside 17–21 °C.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailingAi_GivesThePlanWithNoSteps_AndSaysWhy()
    {
        await using var rig = await RigAsync();
        await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.InternalServerError, "{}");

        await RunAsync(rig);

        var plan = await Store(rig).LoadAsync();
        Assert.False(plan!.FromAi);
        Assert.Empty(plan.Steps);
        Assert.Null(plan.ModelName);
        Assert.Equal("The AI did not answer (LLM request failed with status 500: {}). Nothing is adjusted until the next plan.", plan.Outlook);
        Assert.Single(rig.App.LlmHandler.Calls);
    }

    // The step runs 12:00–13:00 local, and the button asks for a new plan at 12:30.
    [Fact]
    public async Task AFailingAi_DoesNotEndAStepThatIsUnderWay()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));
        await RunAsync(rig);
        var step = Assert.Single((await Store(rig).LoadAsync())!.Steps);

        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.InternalServerError, "{}");
        rig.Time.Now = step.StartUtc.AddMinutes(30);
        await Runner(rig).RemakeAsync(Zone, await rig.Get<PriceSource>().ReadAsync(), default);

        var plan = await Store(rig).LoadAsync();
        Assert.Equal([step], plan!.Steps);
        Assert.False(plan.FromAi);
        Assert.EndsWith("The plan before it goes on until there is a new one.", plan.Outlook);
    }

    [Fact]
    public async Task AfterAFallbackPlan_TheAiIsAskedAgain_OnceTheHoldHasPassed()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.InternalServerError, "{}");
        await RunAsync(rig);

        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));
        rig.Time.Now = rig.Time.Now.AddMinutes(5);
        await RunAsync(rig);
        Assert.False((await Store(rig).LoadAsync())!.FromAi);

        rig.Time.Now = rig.Time.Now.AddMinutes(10);
        await RunAsync(rig);

        var plan = await Store(rig).LoadAsync();
        Assert.True(plan!.FromAi);
        Assert.Equal("Trying again", plan.Trigger);
        Assert.Single(plan.Steps);
    }

    [Fact]
    public async Task AnAnswerThatCannotBeUsed_IsRetriedOnce_ThenGivesNoSteps()
    {
        await using var rig = await RigAsync();
        await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", "still not json"));

        await RunAsync(rig);

        var plan = await Store(rig).LoadAsync();
        Assert.False(plan!.FromAi);
        Assert.Empty(plan.Steps);
        Assert.Equal("The AI's answer could not be used. Nothing is adjusted until the next plan.", plan.Outlook);
        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
        Assert.Contains("Your answer could not be used: ", rig.App.LlmHandler.Body);
    }

    [Fact]
    public async Task AnAnswerThatIsFixedOnTheRetry_IsUsed()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", Answer(instruction.Id)));

        await RunAsync(rig);

        var plan = await Store(rig).LoadAsync();
        Assert.True(plan!.FromAi);
        Assert.Single(plan.Steps);
        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
    }

    [Fact]
    public async Task WithoutAnAiModel_NoCallIsMade_AndThePlanSaysWhy()
    {
        await using var rig = await RigAsync();
        await SaveAdjustmentAsync(rig);
        var providers = rig.Get<ProviderStore>();
        var data = await providers.LoadAsync();
        await providers.DeleteAsync(data.Providers[0].Id);

        await RunAsync(rig);

        var plan = await Store(rig).LoadAsync();
        Assert.Equal("No AI model is set for the day plan. Nothing is adjusted until the next plan.", plan!.Outlook);
        Assert.Empty(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task WithNoActiveAdjustment_NothingIsMade_AndNoCallIsMade()
    {
        await using var rig = await RigAsync();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer("abc12345")));

        await RunAsync(rig);

        Assert.Null(await Store(rig).LoadAsync());
        Assert.Empty(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task APausedAdjustment_IsNotPlanned()
    {
        await using var rig = await RigAsync();
        await SaveAdjustmentAsync(rig, InstructionStatus.Paused);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer("abc12345")));

        await RunAsync(rig);

        Assert.Empty(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task WithNoPrices_NothingIsMade_AndNoCallIsMade()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));

        await Runner(rig).RunDueAsync(Zone, new PriceList([], "SEK/kWh"), default);

        Assert.Null(await Store(rig).LoadAsync());
        Assert.Empty(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task ASecondPass_WithTheSameFacts_MakesNoSecondCall()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));

        await RunAsync(rig);
        await RunAsync(rig);

        Assert.Single(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task AChangedAdjustment_WaitsWithinTheHold_ThenIsPlanned()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));
        await RunAsync(rig);

        instruction.Adjustment!.MaxValue = 22;
        await rig.Get<InstructionStore>().SaveAsync(instruction);
        await RunAsync(rig);
        Assert.Single(rig.App.LlmHandler.Calls);

        rig.Time.Now = rig.Time.Now.AddMinutes(15);
        await RunAsync(rig);

        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
        Assert.Equal("An adjustment changed", (await Store(rig).LoadAsync())!.Trigger);
    }

    // A plan made again reads the steps of the plan before it, so it goes on with what is under way instead of starting over.
    [Fact]
    public async Task ThePlanMadeAgain_ReadsTheEarlierPlansSteps()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));
        await RunAsync(rig);

        await Runner(rig).RemakeAsync(Zone, await rig.Get<PriceSource>().ReadAsync(), default);

        // The input is JSON inside the request's JSON, so its quotes are escaped. The prompt names the field too, but never
        // with a value after it.
        const string earlierPlan = "earlierPlan\\u0022:{\\u0022made\\u0022:";
        Assert.DoesNotContain(earlierPlan, rig.App.LlmHandler.Bodies.First());
        Assert.Contains(earlierPlan, rig.App.LlmHandler.Bodies.Last());
    }

    // A new price series makes a plan for "New prices". The agents' "New prices came" event is not tested here: it comes from
    // the minute pass, whether or not a plan is made (see NewPricesWatchTests).
    [Fact]
    public async Task NewPrices_MakeAPlan()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));
        await RunAsync(rig);

        rig.Time.Now = rig.Time.Now.AddMinutes(15);
        await rig.UsePricesAsync(PlannerRig.Day(0.5m, (12, 1.1m)), null);
        await RunAsync(rig);

        Assert.Equal("New prices", (await Store(rig).LoadAsync())!.Trigger);
    }

    [Fact]
    public async Task ThePlannerPass_MakesTheDayPlan()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));

        await rig.Get<PlannerService>().PlanDueAsync();

        var plan = await Store(rig).LoadAsync();
        Assert.NotNull(plan);
        Assert.Equal("Expensive at noon.", plan.Outlook);
    }

    // The lessons the review writes are in the next plan's input, so the plan can weigh them.
    [Fact]
    public async Task TheLessonsOfAReview_AreInTheNextPlansInput()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        // Plain ASCII, because the request body escapes other characters, and the check reads the body as text.
        const string lesson = "The bedroom dips at night but is over 20.5 degrees in the afternoon.";
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(
            """{"note":"Fine.","suggestions":[]}""",
            $$"""{"adjustments":[{"instructionId":"{{instruction.Id}}","lessons":[{"id":null,"text":"{{lesson}}"}]}]}""",
            Answer(instruction.Id)));

        await rig.Get<DayReviewRunner>().RemakeAsync(new DateOnly(2026, 11, 5), Zone, default);
        await RunAsync(rig);

        Assert.Contains(lesson, rig.App.LlmHandler.Bodies.Last());
    }

    // Today has published prices, so the forecast in the input starts with Saturday. Saturday's date is only in the input
    // through the forecast, because the prompt names the forecast's fields too.
    [Fact]
    public async Task TheForecast_IsInThePlansInput_WhenTheUserTurnedItOn()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        await rig.Get<HomeStore>().SetPriceForecastAsync(PriceForecastSource.SpotNord("SE3"));
        rig.App.ForecastRoutes[ForecastPath] = new FakeRoute(HttpStatusCode.OK, ForecastJson());
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));

        await RunAsync(rig);

        Assert.Contains("2026-11-07", rig.App.LlmHandler.Bodies.Last());
        Assert.Equal(["GET " + ForecastPath], rig.App.ForecastHandler.Calls);
    }

    [Fact]
    public async Task AForecastThatFails_DoesNotStopThePlan()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        await rig.Get<HomeStore>().SetPriceForecastAsync(PriceForecastSource.SpotNord("SE3"));
        rig.App.ForecastRoutes[ForecastPath] = new FakeRoute(HttpStatusCode.InternalServerError, "{}");
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));

        await RunAsync(rig);

        Assert.True((await Store(rig).LoadAsync())!.FromAi);
        Assert.DoesNotContain("2026-11-07", rig.App.LlmHandler.Bodies.Last());
    }

    [Fact]
    public async Task WithTheForecastOff_NothingIsReadOnline()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));

        await RunAsync(rig);

        Assert.Empty(rig.App.ForecastHandler.Calls);
    }

    // The planner runs every few minutes, but the forecast is read at most once an hour.
    [Fact]
    public async Task TheForecast_IsReadAtMostOnceAnHour()
    {
        await using var rig = await RigAsync();
        await rig.Get<HomeStore>().SetPriceForecastAsync(PriceForecastSource.SpotNord("SE3"));
        rig.App.ForecastRoutes[ForecastPath] = new FakeRoute(HttpStatusCode.OK, ForecastJson());

        await rig.Get<PriceForecasts>().ReadAsync(Zone, default);
        rig.Time.Now = rig.Time.Now.AddMinutes(30);
        await rig.Get<PriceForecasts>().ReadAsync(Zone, default);
        Assert.Single(rig.App.ForecastHandler.Calls);

        rig.Time.Now = rig.Time.Now.AddMinutes(31);
        var forecast = await rig.Get<PriceForecasts>().ReadAsync(Zone, default);

        Assert.Equal(2, rig.App.ForecastHandler.Calls.Count);
        Assert.Equal(48, forecast!.Points.Count);
    }

    const string ForecastPath = "/api/v1/forecast/SE3";

    // Friday and Saturday, hour by hour, in SpotNord's shape. Saturday is dearer.
    static string ForecastJson()
    {
        var points = new List<string>();
        foreach (var (date, price) in new[] { ("2026-11-06", 100), ("2026-11-07", 180) })
        {
            for (var hour = 0; hour < 24; hour++)
            {
                points.Add($$"""{"start":"{{date}}T{{hour:00}}:00:00+01:00","priceOre":{{price}},"lowOre":{{price - 20}},"highOre":{{price + 20}}}""");
            }
        }

        return $$"""{"points":[{{string.Join(",", points)}}]}""";
    }

    [Fact]
    public async Task RemakeAsync_MakesThePlanAgain_RightAway_AndIsLogged()
    {
        await using var rig = await RigAsync();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));
        await RunAsync(rig);

        // The hold has not passed, so the due rules would wait. The button makes the plan anyway.
        var prices = await rig.Get<PriceSource>().ReadAsync();
        var plan = await Runner(rig).RemakeAsync(Zone, prices, default);

        Assert.NotNull(plan);
        Assert.Equal(DayPlanRunner.ByHandReason, plan.Trigger);
        Assert.Equal(DayPlanRunner.ByHandReason, (await Store(rig).LoadAsync())!.Trigger);
        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
        Assert.Equal(2, (await DayPlanLogAsync(rig)).Count);
    }

    [Fact]
    public async Task RemakeAsync_WithNoActiveAdjustment_MakesNothing()
    {
        await using var rig = await RigAsync();
        var prices = await rig.Get<PriceSource>().ReadAsync();

        var plan = await Runner(rig).RemakeAsync(Zone, prices, default);

        Assert.Null(plan);
        Assert.Null(await Store(rig).LoadAsync());
        Assert.Empty(rig.App.LlmHandler.Calls);
        Assert.Empty(await DayPlanLogAsync(rig));
    }

    // The home with one adjustment's device, its guard and an outdoor sensor, and prices for today only.
    static async Task<PlannerRig> RigAsync()
    {
        var rig = new PlannerRig();
        rig.Routes["/api/states"] = new FakeRoute(HttpStatusCode.OK, HomeStates);
        await rig.UsePricesAsync(PlannerRig.Day(0.9m, (12, 3.1m)), null);
        return rig;
    }

    static async Task<Instruction> SaveAdjustmentAsync(PlannerRig rig, string status = InstructionStatus.Active, AdjustmentQuota? quota = null)
    {
        var instruction = new Instruction
        {
            Text = "Keep the heat pump low when it is expensive",
            Summary = "Heat pump low when expensive",
            Status = status,
            Adjustment = new Adjustment
            {
                EntityId = HeatPump,
                MinValue = 17,
                MaxValue = 21,
                GuardSensorIds = [Guard],
                GuardBelow = 19m,
                Intent = "Save money when electricity is expensive",
                Quota = quota
            }
        };

        await rig.Get<InstructionStore>().SaveAsync(instruction);
        return instruction;
    }


    // A switch with a quota of 10 kWh in each week, and the count the store holds for it: 6.5 kWh done, or nothing.
    [Fact]
    public async Task AQuota_TheAiSeesWhatIsLeftOfItsCount()
    {
        await using var rig = await RigAsync();
        var quota = new AdjustmentQuota { Amount = 10m, Unit = QuotaUnits.Kwh, EveryDays = 7, PerHour = 7m, MeterSensorId = "sensor.charger_energy" };
        var instruction = await SaveAdjustmentAsync(rig, quota: quota);
        await PutCountAsync(rig, instruction.Id, done: 6.5m);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));

        await RunAsync(rig);

        using var input = FakeLlm.InputSent(rig.App.LlmHandler.Body);
        var left = input.RootElement.GetProperty("adjustments")[0].GetProperty("quota").GetProperty("left");
        Assert.Equal(3.5m, left.GetDecimal());
    }

    [Fact]
    public async Task AQuotaWithNoCount_TheAiSeesTheWholeAmountLeft()
    {
        await using var rig = await RigAsync();
        var quota = new AdjustmentQuota { Amount = 10m, Unit = QuotaUnits.Kwh, EveryDays = 7, PerHour = 7m, MeterSensorId = "sensor.charger_energy" };
        var instruction = await SaveAdjustmentAsync(rig, quota: quota);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Answer(instruction.Id)));

        await RunAsync(rig);

        using var input = FakeLlm.InputSent(rig.App.LlmHandler.Body);
        var left = input.RootElement.GetProperty("adjustments")[0].GetProperty("quota").GetProperty("left");
        Assert.Equal(10m, left.GetDecimal());
    }

    // The count of the period that runs now, as the quota store keeps it.
    static async Task PutCountAsync(PlannerRig rig, string instructionId, decimal done)
    {
        var period = QuotaProgress.PeriodOf(PlannerRig.NowUtc, Zone, 7);
        await rig.Get<QuotaStore>().PutAsync(new QuotaRecord { InstructionId = instructionId, PeriodStartUtc = period.StartUtc, Done = done });
    }

    // One step at noon today, for the adjustment with this id.
    static string Answer(string instructionId)
    {
        return $$"""{"outlook":"Expensive at noon.","steps":[{"instructionId":"{{instructionId}}","date":"2026-11-06","start":"12:00","end":"13:00","value":18,"reason":"Most expensive stretch of the day"}],"watch":[]}""";
    }

    static async Task RunAsync(PlannerRig rig)
    {
        var prices = await rig.Get<PriceSource>().ReadAsync();
        await Runner(rig).RunDueAsync(Zone, prices, default);
    }

    static DayPlanRunner Runner(PlannerRig rig)
    {
        return rig.Get<DayPlanRunner>();
    }

    static DayPlanStore Store(PlannerRig rig)
    {
        return rig.Get<DayPlanStore>();
    }

    static async Task<List<LogEntry>> DayPlanLogAsync(PlannerRig rig)
    {
        var entries = await rig.Get<ActionLog>().ListAsync(ActionLog.MaxEntries);
        return entries.Where(entry => entry.Kind == LogKinds.DayPlan).ToList();
    }
}
