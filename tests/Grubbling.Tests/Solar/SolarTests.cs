using System.Text.Json;
using Grubbling.Planner;
using Grubbling.Solar;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Solar;

// The solar forecast as Home Assistant gives it, and what it does to the price of running one device.
public sealed class SolarTests
{
    [Fact]
    public void TheForecasts_AreAddedUpHourByHour_InUtc()
    {
        const string json = """
            {
              "roof": { "wh_hours": { "2026-11-06T12:00:00+01:00": 1500, "2026-11-06T13:00:00+01:00": 800 } },
              "shed": { "wh_hours": { "2026-11-06T11:00:00+00:00": 200, "2026-11-06T11:30:00+00:00": 300, "odd": 5 } },
              "broken": { }
            }
            """;

        var hours = SolarForecastReader.Read(JsonDocument.Parse(json).RootElement);

        Assert.Equal([new SolarHour(Utc(6, 11), 2.0m), new SolarHour(Utc(6, 12), 0.8m)], hours);
    }

    [Theory]
    [InlineData(5.5, 0.20)] // 5 kW left for a 2 kW device: all of it is own sun, which costs the selling price.
    [InlineData(1.5, 0.60)] // 1 kW left: half sun, half grid.
    [InlineData(0.5, 1.00)] // The home takes it all.
    public void TheSunCoversWhatIsLeft_AfterTheHomesOwnUse(decimal sunKwh, decimal expected)
    {
        var power = Power([new SolarHour(Utc(6, 11), sunKwh)], []);

        Assert.Equal(expected, SolarPrices.Of([Slot(11, 1.00m)], power)[0].Price);
    }

    [Fact]
    public void AnotherGoalsRun_TakesItsShareOfTheSunFirst()
    {
        var power = Power([new SolarHour(Utc(6, 11), 3.5m)], [new PlannedLoad(Utc(6, 11), Utc(6, 12), 3)]);

        Assert.Equal(1.00m, SolarPrices.Of([Slot(11, 1.00m)], power)[0].Price);
    }

    [Fact]
    public void AGoal_RunsInTheSun_WhenThatBeatsTheCheapestGridHour()
    {
        var prices = new PriceList([Slot(11, 0.90m), Slot(12, 1.00m), Slot(13, 0.50m)], "SEK/kWh");
        var power = Power([new SolarHour(Utc(6, 12), 4m)], []);
        var window = new GoalWindow(DeadlineUtc: Utc(6, 14), StartUtc: Utc(6, 11));

        var context = new PlanContext("Heater", TimeZoneInfo.Utc, NowUtc, prices, OneRun: false);
        var without = WindowDecision.Decide(window, TimeSpan.FromHours(1), context);
        var with = WindowDecision.Decide(window, TimeSpan.FromHours(1), context with { Power = power });

        Assert.Equal(Utc(6, 13), Assert.Single(without.Blocks).StartUtc);
        Assert.Equal(Utc(6, 12), Assert.Single(with.Blocks).StartUtc);
        Assert.Contains("(avg 0.20 SEK/kWh", with.Line);
        Assert.EndsWith("The prices count your solar forecast.", with.Line);
        Assert.DoesNotContain("solar", without.Line);
    }

    // A 2 kW device in a home that uses 0.5 kW and is paid 0.20 for what it sells.
    static PlanPower Power(List<SolarHour> hours, List<PlannedLoad> others)
    {
        return new PlanPower(2, null, others, new SolarPlan(hours, HomeUseKw: 0.5m, SellPrice: 0.20m));
    }

    static PriceSlot Slot(int hour, decimal price) => new(Utc(6, hour), Utc(6, hour + 1), price);
}
