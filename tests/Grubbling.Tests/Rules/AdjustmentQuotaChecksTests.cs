using Grubbling.HomeModel;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

// A switch that may wait for cheap hours, as long as it gets an amount in each period: an EV charger's enable switch,
// or a pool pump that runs a number of hours a day.
public sealed class AdjustmentQuotaChecksTests
{
    const string Charger = "switch.car_charger_enable";
    const string Meter = "sensor.car_charger_energy";
    const string PoolPumpId = "switch.pool_pump";

    [Fact]
    public void AKwhQuota_WithAMeterAndPower_IsAccepted()
    {
        Assert.Empty(Problems(CarQuota(), Device(Charger, "switch"), MeterDevice()));
    }

    [Fact]
    public void AnHoursQuota_WithNoMeter_IsAccepted()
    {
        var adjustment = PoolPump();

        Assert.Empty(Problems(adjustment, Device(PoolPumpId, "switch")));
    }

    [Fact]
    public void AProtectedSwitch_IsRefused()
    {
        var device = Device(Charger, "switch") with { IsProtected = true };

        Assert.Contains(Problems(CarQuota(), device, MeterDevice()), problem => problem.Contains("is protected", StringComparison.Ordinal));
    }

    [Fact]
    public void AHeatPump_CannotBeGivenAQuota()
    {
        var adjustment = CarQuota();
        adjustment.EntityId = "climate.heat_pump";
        var heatPump = Device("climate.heat_pump", "climate");

        Assert.Contains(
            "climate.heat_pump cannot be given a quota. It needs a switch or input_boolean.",
            Problems(adjustment, heatPump, MeterDevice()));
    }

    [Fact]
    public void QuotaAndOnWhenExpensive_CannotBeSetTogether()
    {
        var adjustment = CarQuota();
        adjustment.OnWhenExpensive = true;

        Assert.Contains(
            "A quota cannot be combined with onWhenExpensive. Leave one of them out.",
            Problems(adjustment, Device(Charger, "switch"), MeterDevice()));
    }

    [Fact]
    public void AnAmountOfZero_IsRefused()
    {
        var adjustment = CarQuota();
        adjustment.Quota!.Amount = 0;

        Assert.Contains("The quota amount must be more than 0.", Problems(adjustment, Device(Charger, "switch"), MeterDevice()));
    }

    [Fact]
    public void AnUnknownUnit_IsRefused()
    {
        var adjustment = CarQuota();
        adjustment.Quota!.Unit = "litres";

        Assert.Contains("The quota unit must be kWh or hours.", Problems(adjustment, Device(Charger, "switch"), MeterDevice()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    public void APeriodOutsideOneToThirtyOneDays_IsRefused(int everyDays)
    {
        var adjustment = CarQuota();
        adjustment.Quota!.EveryDays = everyDays;

        Assert.Contains(
            "The quota period, everyDays, must be between 1 and 31 days.",
            Problems(adjustment, Device(Charger, "switch"), MeterDevice()));
    }

    [Fact]
    public void AKwhQuota_WithNoMeter_IsRefused()
    {
        var adjustment = CarQuota();
        adjustment.Quota!.MeterSensorId = null;

        Assert.Contains(
            "A quota in kWh needs meterSensorId, the energy sensor that counts kWh up.",
            Problems(adjustment, Device(Charger, "switch")));
    }

    [Fact]
    public void AKwhQuota_WithAMeterNotInTheHome_IsRefused()
    {
        Assert.Contains(
            "sensor.car_charger_energy is not a device in your home.",
            Problems(CarQuota(), Device(Charger, "switch")));
    }

    [Fact]
    public void AKwhQuota_WithAMeterThatIsNotASensor_IsRefused()
    {
        var meter = MeterDevice() with { Domain = "input_number" };

        Assert.Contains(
            "sensor.car_charger_energy is not a sensor. A quota in kWh needs an energy sensor.",
            Problems(CarQuota(), Device(Charger, "switch"), meter));
    }

    [Fact]
    public void AKwhQuota_WithNoPower_IsRefused()
    {
        var adjustment = CarQuota();
        adjustment.Quota!.PerHour = 0;

        Assert.Contains(
            "perHour must be more than 0 for a quota in kWh, such as the charger's power in kW.",
            Problems(adjustment, Device(Charger, "switch"), MeterDevice()));
    }

    [Fact]
    public void AnHoursQuota_WithAMeter_IsRefused()
    {
        var adjustment = PoolPump();
        adjustment.Quota!.MeterSensorId = Meter;

        Assert.Contains(
            "A quota in hours has no meter. Leave meterSensorId out.",
            Problems(adjustment, Device(PoolPumpId, "switch"), MeterDevice()));
    }

    [Fact]
    public void AKwhAmount_MoreThanThePeriodCanGive_IsRefused()
    {
        // 40 kWh at 1 kW is 40 hours on, and a day has only 24.
        var adjustment = CarQuota();
        adjustment.Quota!.EveryDays = 1;
        adjustment.Quota.PerHour = 1;

        Assert.Contains(
            "The quota needs more hours on than its period has. Lower the amount, raise perHour, or make the period longer.",
            Problems(adjustment, Device(Charger, "switch"), MeterDevice()));
    }

    [Fact]
    public void AnHoursAmount_MoreThanThePeriodHas_IsRefused()
    {
        var adjustment = PoolPump();
        adjustment.Quota!.Amount = 25;

        Assert.Contains(
            "The quota needs more hours on than its period has. Lower the amount, raise perHour, or make the period longer.",
            Problems(adjustment, Device(PoolPumpId, "switch")));
    }

    [Fact]
    public void ARun_IsRefused()
    {
        var adjustment = CarQuota();
        adjustment.Runs = new AdjustmentRuns { OnMode = "heat", MaxMinutes = 45 };

        Assert.Contains("A quota has no runs. Leave runs out.", Problems(adjustment, Device(Charger, "switch"), MeterDevice()));
    }

    [Fact]
    public void ATemperatureGuard_IsRefused()
    {
        var adjustment = CarQuota();
        adjustment.GuardBelow = 20m;

        Assert.Contains(
            "A quota has no temperature guard. Leave guardSensorIds, guardBelow and guardAbove out.",
            Problems(adjustment, Device(Charger, "switch"), MeterDevice()));
    }

    [Fact]
    public void AnIntent_IsNeeded()
    {
        var adjustment = CarQuota();
        adjustment.Intent = "";

        Assert.Contains(
            "The adjustment needs an intent, the user's purpose in one sentence.",
            Problems(adjustment, Device(Charger, "switch"), MeterDevice()));
    }

    static Adjustment CarQuota()
    {
        return new Adjustment
        {
            EntityId = Charger,
            Intent = "About 40 kWh a week, preferably when electricity is cheap.",
            Quota = new AdjustmentQuota
            {
                Amount = 40,
                Unit = QuotaUnits.Kwh,
                EveryDays = 7,
                MeterSensorId = Meter,
                PerHour = 7
            }
        };
    }

    static Adjustment PoolPump()
    {
        return new Adjustment
        {
            EntityId = PoolPumpId,
            Intent = "Run 6 hours a day, when electricity is cheapest.",
            Quota = new AdjustmentQuota { Amount = 6, Unit = QuotaUnits.Hours, EveryDays = 1 }
        };
    }

    static HomeDevice Device(string entityId, string domain)
    {
        return new HomeDevice { EntityId = entityId, Name = entityId, Domain = domain, State = "off" };
    }

    static HomeDevice MeterDevice()
    {
        return new HomeDevice { EntityId = Meter, Name = "Car charger energy", Domain = "sensor", State = "1234", Unit = "kWh" };
    }

    static List<string> Problems(Adjustment adjustment, params HomeDevice[] devices)
    {
        var home = new HomeSnapshot { Unassigned = [.. devices] };
        var (problems, _) = InstructionValidator.Check(new Instruction { Adjustment = adjustment }, home);
        return problems;
    }
}
