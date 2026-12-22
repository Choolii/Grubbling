using System.Text.Json;
using Grubbling.DayPlans;
using Grubbling.Outlook;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Outlook;

// What the AI reads to look at the coming days. Today has published prices, and the forecast runs on into Saturday.
public sealed class DaysAheadBuilderTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public void ADeviceWithAQuota_CarriesItsQuota_WithWhatIsLeft()
    {
        var quotas = new Dictionary<string, QuotaStatus> { ["quota123"] = Status(done: 6.5m, left: 3.5m) };

        var request = Build([QuotaAdjustment()], quotas);

        var device = Assert.Single(request!.Input.Adjustments);
        Assert.Equal("switch.ev_charger_enable", device.EntityId);
        Assert.NotNull(device.Quota);
        Assert.Equal(10m, device.Quota.Amount);
        Assert.Equal(3.5m, device.Quota.Left);
        Assert.Equal("2026-11-13 00:00", device.Quota.PeriodEnd);
    }

    [Fact]
    public void ADeviceWithoutAQuota_HasNoQuota_InTheJson()
    {
        var instruction = QuotaAdjustment();
        instruction.Adjustment!.Quota = null;

        var request = Build([instruction], quotas: null);

        Assert.Null(Assert.Single(request!.Input.Adjustments).Quota);
        var json = JsonSerializer.Serialize(request.Input);
        Assert.DoesNotContain("quota", json);
    }

    // Without a forecast for today there is no look at the coming days, so nothing is built.
    [Fact]
    public void WithoutAForecastForToday_NothingIsBuilt()
    {
        var points = Points(PlannerRig.SaturdayStartUtc, 24);

        var request = DaysAheadBuilder.Build(
            PlannerRig.NowUtc,
            Zone,
            Prices(),
            new PriceForecast(PriceForecastSource.SpotNord("SE3"), points),
            [QuotaAdjustment()],
            earlier: null);

        Assert.Null(request);
    }

    static DaysAheadRequest? Build(List<Instruction> adjustments, Dictionary<string, QuotaStatus>? quotas)
    {
        var forecast = new PriceForecast(PriceForecastSource.SpotNord("SE3"), Points(PlannerRig.FridayStartUtc, 48));
        return DaysAheadBuilder.Build(PlannerRig.NowUtc, Zone, Prices(), forecast, adjustments, earlier: null, quotas);
    }

    static Instruction QuotaAdjustment()
    {
        return new Instruction
        {
            Id = "quota123",
            Text = "Charge the car 10 kWh each week",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = "switch.ev_charger_enable",
                Intent = "Charge the car by Sunday, in the cheapest hours.",
                Quota = new AdjustmentQuota { Amount = 10m, Unit = QuotaUnits.Kwh, EveryDays = 7, PerHour = 7m, MeterSensorId = "sensor.charger_energy" }
            }
        };
    }

    // The period is the week that ends at local midnight on Friday 13 November.
    static QuotaStatus Status(decimal done, decimal left)
    {
        var period = new QuotaPeriod(PlannerRig.Utc(5, 23), PlannerRig.Utc(12, 23));
        return new QuotaStatus(period, done, left, HoursNeeded: 0.5m, HoursLeft: 100m, Reached: false, MustRunNow: false);
    }

    // Hourly forecast points from a start, at a flat price.
    static List<ForecastPoint> Points(DateTimeOffset start, int hours)
    {
        return Enumerable.Range(0, hours)
            .Select(hour => new ForecastPoint(start.AddHours(hour), 1m, 0.8m, 1.2m))
            .ToList();
    }

    static PriceList Prices()
    {
        var slots = Enumerable.Range(0, 24)
            .Select(hour => new PriceSlot(PlannerRig.FridayStartUtc.AddHours(hour), PlannerRig.FridayStartUtc.AddHours(hour + 1), 1m))
            .ToList();
        return new PriceList(slots, "SEK/kWh");
    }
}
