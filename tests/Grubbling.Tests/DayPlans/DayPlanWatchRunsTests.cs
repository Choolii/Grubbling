using Grubbling.DayPlans;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// A watch on the sensor of a place heated in runs is moved under its floor, so normal heating does not make new plans.
public sealed class DayPlanWatchRunsTests
{
    const string Sensor = "sensor.cabin";

    [Fact]
    public void AWatchByTheFloorOfAPlaceThatRunsInTurns_IsMovedUnderIt()
    {
        var kept = Check(16.5m, Adjustment(floor: 16m, runs: true));

        Assert.Equal(15m, kept);
    }

    [Fact]
    public void AWatchAlreadyWellUnderTheFloor_IsKept()
    {
        var kept = Check(12m, Adjustment(floor: 16m, runs: true));

        Assert.Equal(12m, kept);
    }

    [Fact]
    public void ASensorThatAlsoGuardsAnotherKindOfDevice_KeepsItsLimit()
    {
        var kept = Check(16.5m, Adjustment(floor: 16m, runs: true), Adjustment(floor: 16m, runs: false));

        Assert.Equal(16.5m, kept);
    }

    static decimal? Check(decimal below, params AdjustmentFacts[] adjustments)
    {
        var input = new DayPlanInput("2026-11-06 12:00", [], [.. adjustments], [], string.Empty);
        var items = new List<ReadWatch> { new(Sensor, below, null, "Cold") };

        return Assert.Single(DayPlanWatchChecks.Check(items, input)).Below;
    }

    static AdjustmentFacts Adjustment(decimal floor, bool runs)
    {
        return new AdjustmentFacts(
            "abc12345", "switch.heater", "Heater", "Keep it warm", "Keep it warm", 16m, 22m, null, null, null, floor,
            [new SensorReading(Sensor, "Cabin", 16.2m)], [], [], null, "switch",
            Runs: runs ? new RunFacts("on", 45, null, 15, IsOn: false) : null);
    }
}
