using System.Net;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Outlook;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Outlook;

// The look at the coming days with the planner's clock, a fake Home Assistant, a fake forecast and a fake AI. Today has
// published prices and the forecast adds Saturday.
public sealed class DaysAheadRunnerTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    const string ForecastPath = "/api/v1/forecast/SE3";

    const string Look = """{"summary":"Saturday looks dearer.","days":[{"date":"2026-11-06","kind":"normal","note":"Like most days"},{"date":"2026-11-07","kind":"expensive","note":"Clearly dearer","sure":false}]}""";

    const string HomeStates = """
        [
          {"entity_id":"climate.heat_pump","state":"heat","attributes":{"friendly_name":"Heat pump","temperature":20,"current_temperature":20.4,"min_temp":5,"max_temp":30}}
        ]
        """;

    [Fact]
    public async Task ALook_IsMade_Kept_AndLogged_Once()
    {
        await using var rig = await RigAsync(withForecast: true);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Look));

        await RunAsync(rig);
        await RunAsync(rig);

        var look = await rig.Get<DaysAheadStore>().LoadAsync();
        Assert.NotNull(look);
        Assert.True(look.FromAi);
        Assert.Equal("First look", look.Trigger);
        Assert.Equal("Saturday looks dearer.", look.Summary);
        Assert.Equal([DayAheadKinds.Normal, DayAheadKinds.Expensive], look.Days.Select(day => day.Kind));
        Assert.False(look.Days[1].Sure);
        Assert.Single(rig.App.LlmHandler.Calls);

        var entries = await rig.Get<ActionLog>().ListAsync(ActionLog.MaxEntries);
        var entry = Assert.Single(entries, item => item.Kind == LogKinds.DaysAhead);
        Assert.Equal("Saturday looks dearer.", entry.Message);
        Assert.Equal("Sat 7 Nov", entry.Details![1].Label);
        Assert.Equal("expensive, unsure — Clearly dearer", entry.Details[1].Value);
    }

    [Fact]
    public async Task WithoutAForecast_NothingIsMade()
    {
        await using var rig = await RigAsync(withForecast: false);

        await RunAsync(rig);

        Assert.Null(await rig.Get<DaysAheadStore>().LoadAsync());
        Assert.Empty(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task AFailingAi_KeepsALookThatSaysWhy()
    {
        await using var rig = await RigAsync(withForecast: true);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.InternalServerError, "{}");

        await RunAsync(rig);

        var look = await rig.Get<DaysAheadStore>().LoadAsync();
        Assert.False(look!.FromAi);
        Assert.Empty(look.Days);
        Assert.StartsWith("The AI did not answer", look.Summary);
    }

    // The look reads what is left of a quota, so it can say which days suit the switch before its period ends.
    [Fact]
    public async Task AQuota_TheLookSeesWhatIsLeft()
    {
        var quota = new AdjustmentQuota { Amount = 10m, Unit = QuotaUnits.Kwh, EveryDays = 7, PerHour = 7m, MeterSensorId = "sensor.charger_energy" };
        await using var rig = await RigAsync(withForecast: true, quota: quota);
        var instruction = (await rig.Get<InstructionStore>().ListAsync()).Single();
        var period = QuotaProgress.PeriodOf(PlannerRig.NowUtc, Zone, 7);
        await rig.Get<QuotaStore>().PutAsync(new QuotaRecord { InstructionId = instruction.Id, PeriodStartUtc = period.StartUtc, Done = 6.5m });
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Look));

        await RunAsync(rig);

        using var input = FakeLlm.InputSent(rig.App.LlmHandler.Body);
        var device = input.RootElement.GetProperty("adjustments")[0];
        Assert.Equal(3.5m, device.GetProperty("quota").GetProperty("left").GetDecimal());
        Assert.Equal("2026-11-09 00:00", device.GetProperty("quota").GetProperty("periodEnd").GetString());
    }

    // The day plan made on the same pass reads the look.
    [Fact]
    public async Task ThePlannerPass_GivesTheLookToTheDayPlan()
    {
        await using var rig = await RigAsync(withForecast: true);
        var dayPlan = """{"outlook":"Calm.","steps":[],"watch":[]}""";
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(Look, dayPlan));

        await rig.Get<PlannerService>().PlanDueAsync();

        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
        Assert.Contains("Saturday looks dearer.", rig.App.LlmHandler.Bodies.Last());
        Assert.Equal("Calm.", (await rig.Get<DayPlanStore>().LoadAsync())!.Outlook);
    }

    static async Task<PlannerRig> RigAsync(bool withForecast, AdjustmentQuota? quota = null)
    {
        var rig = new PlannerRig();
        rig.Routes["/api/states"] = new FakeRoute(HttpStatusCode.OK, HomeStates);
        await rig.UsePricesAsync(PlannerRig.Day(0.9m, (12, 3.1m)), null);
        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Text = "Keep the heat pump low when it is expensive",
            Summary = "Heat pump low when expensive",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment { EntityId = "climate.heat_pump", MinValue = 17, MaxValue = 21, Intent = "Save money", Quota = quota }
        });

        if (withForecast)
        {
            await rig.Get<HomeStore>().SetPriceForecastAsync(PriceForecastSource.SpotNord("SE3"));
            rig.App.ForecastRoutes[ForecastPath] = new FakeRoute(HttpStatusCode.OK, ForecastJson());
        }

        return rig;
    }

    static async Task RunAsync(PlannerRig rig)
    {
        var prices = await rig.Get<PriceSource>().ReadAsync();
        await rig.Get<DaysAheadRunner>().RunDueAsync(Zone, prices, default);
    }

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
}
