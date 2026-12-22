using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The watch list: only devices the plan knows, each with a number to watch, and at most five.
public sealed class DayPlanWatchChecksTests
{
    [Fact]
    public void AGuardSensor_IsKept()
    {
        var kept = DayPlanWatchChecks.Check([Item("sensor.vardagsrum", below: 20.5m)], Input());

        Assert.Equal("sensor.vardagsrum", Assert.Single(kept).EntityId);
    }

    [Fact]
    public void AnOutdoorSensor_IsKept_WithItsAbove()
    {
        var kept = DayPlanWatchChecks.Check([Item("sensor.ute", above: 5m)], Input());

        var watch = Assert.Single(kept);
        Assert.Null(watch.Below);
        Assert.Equal(5m, watch.Above);
    }

    [Fact]
    public void AnAdjustmentsDevice_IsKept()
    {
        var kept = DayPlanWatchChecks.Check([Item("climate.heat_pump", below: 18m)], Input());

        Assert.Single(kept);
    }

    [Fact]
    public void AnEntityThatIsNotInTheInput_IsDropped()
    {
        var kept = DayPlanWatchChecks.Check([Item("sensor.garage", below: 1m)], Input());

        Assert.Empty(kept);
    }

    [Fact]
    public void AnItemWithNeitherBelowNorAbove_IsDropped()
    {
        var kept = DayPlanWatchChecks.Check([Item("sensor.vardagsrum")], Input());

        Assert.Empty(kept);
    }

    [Fact]
    public void AnItemWithoutAnEntity_IsDropped()
    {
        var kept = DayPlanWatchChecks.Check([new ReadWatch(null, 20m, null, "Nothing")], Input());

        Assert.Empty(kept);
    }

    [Fact]
    public void MoreThanFiveItems_AreCutToFive()
    {
        var items = Enumerable.Range(0, 7).Select(_ => Item("sensor.vardagsrum", below: 20m)).ToList();

        var kept = DayPlanWatchChecks.Check(items, Input());

        Assert.Equal(DayPlanWatchChecks.MaxItems, kept.Count);
    }

    [Fact]
    public void BlankItemsDoNotUseUpTheFive()
    {
        var items = new List<ReadWatch>
        {
            Item("sensor.nope", below: 1m),
            Item("sensor.nope", below: 1m),
            Item("sensor.vardagsrum", below: 20m)
        };

        var kept = DayPlanWatchChecks.Check(items, Input());

        Assert.Equal("sensor.vardagsrum", Assert.Single(kept).EntityId);
    }

    [Fact]
    public void AnItemAlreadyPastItsLimit_IsMarkedTrueWhenMade()
    {
        var items = DayPlanWatchChecks.Check([Item("sensor.vardagsrum", below: 21m)], Input());

        var marked = DayPlanWatchChecks.MarkTrueNow(items, Devices("20.8"));

        Assert.True(Assert.Single(marked).TrueWhenMade);
    }

    [Fact]
    public void AnItemNotPastItsLimit_IsNotMarked()
    {
        var items = DayPlanWatchChecks.Check([Item("sensor.vardagsrum", below: 20.5m)], Input());

        var marked = DayPlanWatchChecks.MarkTrueNow(items, Devices("20.8"));

        Assert.False(Assert.Single(marked).TrueWhenMade);
    }

    [Fact]
    public void AnUnavailableSensor_IsNotMarkedAsPastItsLimit()
    {
        Assert.False(DayPlanWatchChecks.MarkTrueNow(
            [new DayPlanWatch("sensor.vardagsrum", 20m, null, "Watch it")],
            Devices("unavailable")).Single().TrueWhenMade);
    }

    [Fact]
    public void Crosses_IsTrueAboveTheLimit_ForAnAboveItem()
    {
        var item = new DayPlanWatch("sensor.ute", null, 5m, "Warm");

        Assert.True(DayPlanWatchChecks.Crosses(item, 5.5m));
        Assert.False(DayPlanWatchChecks.Crosses(item, 5m));
    }

    static Dictionary<string, HomeDevice> Devices(string state)
    {
        return new Dictionary<string, HomeDevice>
        {
            ["sensor.vardagsrum"] = new HomeDevice { EntityId = "sensor.vardagsrum", Name = "Living room", Domain = "sensor", State = state }
        };
    }

    static ReadWatch Item(string entityId, decimal? below = null, decimal? above = null)
    {
        return new ReadWatch(entityId, below, above, "Watch it");
    }

    // Knows the adjustment's device, its guard sensor and one outdoor sensor.
    static DayPlanInput Input()
    {
        var adjustment = new AdjustmentFacts(
            InstructionId: "abc12345",
            EntityId: "climate.heat_pump",
            Name: "Heat pump",
            Intent: "Save money",
            Text: "Keep it low",
            MinValue: 17,
            MaxValue: 21,
            NormalValue: null,
            CurrentSetting: 20,
            CurrentTemperature: 20.4m,
            GuardBelow: 19m,
            GuardSensors: [new SensorReading("sensor.vardagsrum", "Living room", 20.8m)],
            Lessons: [],
            ReadyBy: [],
            ReadyAtLeast: null,
            Kind: "climate");

        return new DayPlanInput(
            "2026-11-06 11:00",
            [],
            [adjustment],
            [new SensorReading("sensor.ute", "Outdoor", -2.5m)],
            string.Empty);
    }
}
