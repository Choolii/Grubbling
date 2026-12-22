using Grubbling.Economy;
using Xunit;

namespace Grubbling.Tests.Economy;

// The adjusted devices' energy over some days. Moved is the average cost minus the cost, so above zero means the use was
// timed in cheaper hours than the day's average.
public sealed class AdjustmentEnergyTests
{
    static readonly Dictionary<string, string> Names = new() { ["a"] = "Heat pump low when expensive" };

    [Fact]
    public void Days_AreGroupedPerInstruction()
    {
        var days = new List<EnergyDay> { Day("a", 1m, 1m, 1.5m), Day("a", 2m, 2m, 2.5m), Day("b", 4m, 3m, 3m) };

        var view = AdjustmentEnergy.Of(days, Names, []);

        Assert.Equal(2, view.PerAdjustment.Count);
        var row = view.PerAdjustment.Single(item => item.InstructionId == "a");
        Assert.Equal(2, row.Days);
        Assert.Equal(3m, row.Kwh);
    }

    [Fact]
    public void Moved_IsTheAverageCostMinusTheCost()
    {
        var days = new List<EnergyDay> { Day("a", 2m, 4m, 5m) };

        var view = AdjustmentEnergy.Of(days, Names, []);

        Assert.Equal(1m, view.Moved);
        Assert.Equal(1m, view.PerAdjustment[0].Moved);
    }

    // The day without prices still counts its kWh, but its cost is left out of the cost and of the timing.
    [Fact]
    public void ADayWithoutPrices_CountsKwh_ButNotCost()
    {
        var days = new List<EnergyDay> { Day("a", 2m, 4m, 5m), Day("a", 3m, null, null) };

        var view = AdjustmentEnergy.Of(days, Names, []);

        var row = Assert.Single(view.PerAdjustment);
        Assert.Equal(5m, row.Kwh);
        Assert.Equal(4m, row.Cost);
        Assert.Equal(5m, row.AverageCost);
        Assert.Equal(1m, row.Moved);
        Assert.Equal(5m, view.Kwh);
    }

    [Fact]
    public void WithNoPricesAtAll_CostAndMovedAreNull()
    {
        var days = new List<EnergyDay> { Day("a", 2m, null, null) };

        var view = AdjustmentEnergy.Of(days, Names, []);

        Assert.Null(view.Cost);
        Assert.Null(view.Moved);
        Assert.Equal(2m, view.Kwh);
    }

    [Fact]
    public void Name_IsTheInstructionsName_OrTheIdWhenItHasNone()
    {
        var days = new List<EnergyDay> { Day("a", 1m, 1m, 1m), Day("z", 1m, 1m, 1m) };

        var view = AdjustmentEnergy.Of(days, Names, []);

        Assert.Equal("Heat pump low when expensive", view.PerAdjustment.Single(row => row.InstructionId == "a").Name);
        Assert.Equal("z", view.PerAdjustment.Single(row => row.InstructionId == "z").Name);
    }

    [Fact]
    public void WithoutSensor_IsPassedThrough()
    {
        var view = AdjustmentEnergy.Of([], Names, ["Floor heat"]);

        Assert.Equal(["Floor heat"], view.WithoutSensor);
        Assert.Empty(view.PerAdjustment);
    }

    static EnergyDay Day(string instructionId, decimal kwh, decimal? cost, decimal? averageCost)
    {
        return new EnergyDay(new DateOnly(2026, 11, 5), instructionId, "climate.heat_pump", "sensor.heat_pump_energy", kwh, cost, averageCost, "SEK/kWh");
    }
}
