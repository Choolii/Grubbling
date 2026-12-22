using System.Net;
using Grubbling.DayPlans;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// A number adjustment through the app: a fake Home Assistant, the real stores and the real runner. The number is a heat
// pump's temperature control offset, at 0 before the change. The planned step is 12:00–13:00 local, which is 11:00–12:00 UTC.
public sealed class NumberAdjustmentTests
{
    const string Number = "number.space_heating_temperature_control";
    const string InstructionId = "num12345";
    const string SetRoute = "/api/services/number/set_value";
    const string SetCall = "POST " + SetRoute;
    const string NumberRoute = "/api/states/number.space_heating_temperature_control";

    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    const string NumberJson = """
        {"entity_id":"number.space_heating_temperature_control","state":"0","attributes":{"friendly_name":"Temperature Control","min":-10,"max":10,"step":1,"unit_of_measurement":"°C"}}
        """;

    const string HomeStates = """
        [
          {"entity_id":"number.space_heating_temperature_control","state":"0","attributes":{"friendly_name":"Temperature Control","min":-10,"max":10,"step":1,"unit_of_measurement":"°C"}}
        ]
        """;

    [Fact]
    public async Task AStep_IsSet_WithTheNumberServiceAndTheValue()
    {
        await using var rig = await RigAsync();

        await RunAsync(rig, PlannerRig.Utc(6, 11));

        Assert.Equal([SetCall], ServiceCalls(rig));
        Assert.Contains("\"value\":3", LastServiceBody(rig));
    }

    [Fact]
    public async Task TheNumber_IsPutBack_WhenTheStepIsOver()
    {
        await using var rig = await RigAsync();
        await RunAsync(rig, PlannerRig.Utc(6, 11));

        await RunAsync(rig, PlannerRig.Utc(6, 12));

        Assert.Equal([SetCall, SetCall], ServiceCalls(rig));
        Assert.Contains("\"value\":0", LastServiceBody(rig));
    }

    static async Task<PlannerRig> RigAsync()
    {
        var rig = new PlannerRig(changeSettings: settings => settings.DryRun = false);
        rig.Routes["/api/states"] = new FakeRoute(HttpStatusCode.OK, HomeStates);
        rig.Routes[NumberRoute] = new FakeRoute(HttpStatusCode.OK, NumberJson);

        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Id = InstructionId,
            Text = "Raise the heat pump's offset before expensive days",
            Summary = "Heat pump offset up before expensive days",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = Number,
                MinValue = 0,
                MaxValue = 10,
                NormalValue = null,
                Intent = "Store heat when the next day is expensive"
            }
        });

        await rig.Get<DayPlanStore>().SaveAsync(Plan());
        return rig;
    }

    // One step: 3 from 12:00 to 13:00 local, for the number.
    static DayPlan Plan()
    {
        return new DayPlan(
            Day: new DateOnly(2026, 11, 6),
            MadeAtUtc: PlannerRig.NowUtc,
            Trigger: "First plan",
            Outlook: "Expensive tomorrow.",
            Steps: [new DayPlanStep(InstructionId, Number, PlannerRig.Utc(6, 11), PlannerRig.Utc(6, 12), 3m, "Store heat before the expensive day")],
            Struck: [],
            Watch: [],
            FromAi: true,
            ModelName: "Test AI · test-model",
            PriceFingerprint: "prices",
            AdjustmentsKey: "num12345:1");
    }

    static async Task RunAsync(PlannerRig rig, DateTimeOffset nowUtc)
    {
        rig.Time.Now = nowUtc;
        await rig.Get<AdjustmentRunner>().RunAsync(Zone, null, CancellationToken.None);
    }

    static List<string> ServiceCalls(PlannerRig rig)
    {
        return rig.App.HomeHandler.Calls
            .Where(call => call.StartsWith("POST /api/services/", StringComparison.Ordinal))
            .ToList();
    }

    // The body of the last service call. Other requests after it have no body of their own.
    static string LastServiceBody(PlannerRig rig)
    {
        var handler = rig.App.HomeHandler;
        var bodies = handler.Calls
            .Zip(handler.Bodies)
            .Where(pair => pair.First.StartsWith("POST /api/services/", StringComparison.Ordinal))
            .Select(pair => pair.Second)
            .ToList();

        return bodies[^1];
    }
}
