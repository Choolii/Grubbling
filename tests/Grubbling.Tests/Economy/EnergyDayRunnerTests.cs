using System.Net;
using Grubbling.Checks;
using Grubbling.Economy;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Economy;

// Yesterday's energy is written once a day. The rig's clock is Friday 11:00 in Stockholm, so yesterday is Thursday.
public sealed class EnergyDayRunnerTests
{
    const string HeatPump = "climate.heat_pump";
    const string Meter = "sensor.heat_pump_energy";
    const string MeterRoute = "/api/states/" + Meter;
    static readonly TimeZoneInfo StockholmZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public async Task YesterdayIsWrittenOnce_ForAnAdjustedDeviceWithAnEnergySensor()
    {
        await using var rig = new PlannerRig();
        await rig.Get<HomeStore>().SaveProfileAsync(new DeviceProfile { EntityId = HeatPump, EnergySensorId = Meter });
        await rig.Get<InstructionStore>().SaveAsync(HeatPumpAdjustment());
        rig.Routes[MeterRoute] = new FakeRoute(HttpStatusCode.OK, "{\"entity_id\":\"" + Meter + "\",\"state\":\"12\",\"attributes\":{\"unit_of_measurement\":\"kWh\"}}");
        rig.SetHistory(History(("10", Utc(4, 23)), ("12", Utc(5, 2))));
        await rig.Get<PriceHistory>().MergeAsync(ThursdayPrices(), "SEK/kWh");

        await RunAsync(rig);

        var day = Assert.Single(await rig.Get<EnergyDayStore>().ListAsync());
        Assert.Equal(new DateOnly(2026, 11, 5), day.Day);
        Assert.Equal(HeatPump, day.EntityId);
        Assert.Equal(2m, day.Kwh);

        // Running again the same day reads nothing new, so the history that changed now is not written.
        rig.SetHistory(History(("10", Utc(4, 23)), ("50", Utc(5, 2))));
        await RunAsync(rig);

        var again = Assert.Single(await rig.Get<EnergyDayStore>().ListAsync());
        Assert.Equal(2m, again.Kwh);
    }

    [Fact]
    public async Task ASwitchWithoutAnEnergySensor_IsEstimatedFromItsPower()
    {
        await using var rig = new PlannerRig();
        await rig.Get<HomeStore>().SaveProfileAsync(new DeviceProfile { EntityId = "switch.heater", PowerKw = 0.8m });
        var instruction = HeatPumpAdjustment();
        instruction.Adjustment!.EntityId = "switch.heater";
        instruction.Adjustment.Runs = new AdjustmentRuns { OnMode = "on", MaxMinutes = 45 };
        await rig.Get<InstructionStore>().SaveAsync(instruction);
        rig.SetHistory(History(("on", Utc(5, 1)), ("off", Utc(5, 3))));

        await RunAsync(rig);

        var day = Assert.Single(await rig.Get<EnergyDayStore>().ListAsync());
        Assert.Equal(1.6m, day.Kwh);
        Assert.True(day.Estimated);
    }

    static Task RunAsync(PlannerRig rig)
    {
        return rig.Get<EnergyDayRunner>().RunDueAsync(StockholmZone, "SEK/kWh", default);
    }

    static Instruction HeatPumpAdjustment()
    {
        return new Instruction
        {
            Text = "Keep the heat pump low when it is expensive",
            Summary = "Heat pump low when expensive",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment { EntityId = HeatPump, MinValue = 17, MaxValue = 21 }
        };
    }

    // Thursday's hourly prices, from its midnight in Stockholm, which is 23:00 UTC on Wednesday.
    static List<Grubbling.Planner.PriceSlot> ThursdayPrices()
    {
        return PriceFixtures.HourlySlots(Utc(4, 23), Enumerable.Repeat(0.5m, 24), 60);
    }
}
