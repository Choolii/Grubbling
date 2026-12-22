using Grubbling.HomeModel;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class AdjustmentChecksTests
{
    [Fact]
    public void Check_AcceptsValidHeatPumpAdjustment()
    {
        var (problems, warnings) = CheckAdjustment(HeatPumpAdjustment(), ValidHome());

        Assert.Empty(problems);
        Assert.Empty(warnings);
    }

    [Fact]
    public void Check_AcceptsNormalValue_InsideTheLimits()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.NormalValue = 21m;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_ReportsDevice_NotInHome()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.EntityId = "climate.nope";

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Contains("climate.nope is not a device in your home.", problems);
    }

    [Fact]
    public void Check_ReportsAdjustment_WithoutEntity()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.EntityId = null;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Contains("The adjustment needs an entityId.", problems);
    }

    [Theory]
    [InlineData("switch.floor_heat")]
    [InlineData("light.kitchen")]
    public void Check_ReportsDevice_WhichHasNoTemperatureSetting(string entityId)
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.EntityId = entityId;
        var home = HomeWith(Device(entityId), Sensor("sensor.vardagsrum"), Sensor("sensor.sovrum"));

        var (problems, _) = CheckAdjustment(adjustment, home);

        Assert.Contains($"{entityId} cannot be adjusted. An adjustment needs a climate, water_heater or number.", problems);
    }

    [Fact]
    public void Check_ReportsProtectedDevice()
    {
        var home = HomeWith(HeatPump(isProtected: true), Sensor("sensor.vardagsrum"), Sensor("sensor.sovrum"));

        var (problems, _) = CheckAdjustment(HeatPumpAdjustment(), home);

        Assert.Contains("climate.luftvarmepump is protected, so Grubbling will not change it.", problems);
    }

    [Theory]
    [InlineData(17, 17)]
    [InlineData(21, 17)]
    public void Check_ReportsLowest_NotBelowHighest(int minValue, int maxValue)
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.MinValue = minValue;
        adjustment.MaxValue = maxValue;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Contains("The lowest setting must be below the highest setting.", problems);
    }

    [Fact]
    public void Check_ReportsLowest_BelowTheDevicesMinimum()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.MinValue = 10m;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Contains("10 °C is outside the range climate.luftvarmepump allows.", problems);
    }

    [Fact]
    public void Check_ReportsHighest_AboveTheDevicesMaximum()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.MaxValue = 35m;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Contains("35 °C is outside the range climate.luftvarmepump allows.", problems);
    }

    [Fact]
    public void Check_AcceptsAnyLimits_WhenDeviceReportsNoRange()
    {
        var home = HomeWith(HeatPump(min: null, max: null), Sensor("sensor.vardagsrum"), Sensor("sensor.sovrum"));
        var adjustment = HeatPumpAdjustment();
        adjustment.MinValue = 5m;
        adjustment.MaxValue = 40m;

        var (problems, _) = CheckAdjustment(adjustment, home);

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_ReportsGuardSensor_NotInHome()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.GuardSensorIds = ["sensor.nope"];

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Contains("sensor.nope is not a device in your home.", problems);
    }

    [Fact]
    public void Check_ReportsGuardSensor_WhichIsNotATemperatureSensor()
    {
        var home = HomeWith(HeatPump(), Sensor("sensor.vardagsrum"), Sensor("sensor.power_meter", deviceClass: "power"));
        var adjustment = HeatPumpAdjustment();
        adjustment.GuardSensorIds = ["sensor.vardagsrum", "sensor.power_meter"];

        var (problems, _) = CheckAdjustment(adjustment, home);

        Assert.Contains("sensor.power_meter is not a temperature sensor.", problems);
    }

    [Fact]
    public void Check_ReportsGuardBelow_WithoutAnyGuardSensor()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.GuardSensorIds = [];

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Contains("The guard needs at least one temperature sensor, because guardBelow is set.", problems);
    }

    [Fact]
    public void Check_AcceptsGuardAbove_OverGuardBelow()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.GuardAbove = adjustment.GuardBelow + 3;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_ReportsGuardAbove_NotOverGuardBelow()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.GuardAbove = adjustment.GuardBelow;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Contains("guardAbove must be higher than guardBelow, or nothing could ever be raised or lowered.", problems);
    }

    [Fact]
    public void Check_ReportsGuardAbove_WithoutAnyGuardSensor()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.GuardSensorIds = [];
        adjustment.GuardBelow = null;
        adjustment.GuardAbove = 23m;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Contains("The upper limit needs at least one temperature sensor, because guardAbove is set.", problems);
    }

    [Fact]
    public void Check_AcceptsGuardSensors_WithoutGuardBelow_AsSensorsToWatch()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.GuardBelow = null;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_TreatsMissingGuardList_AsNoGuard()
    {
        // The drafted JSON may write null for the list. That means no guard, not a crash.
        var adjustment = HeatPumpAdjustment();
        adjustment.GuardSensorIds = null!;
        adjustment.GuardBelow = null;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_ReportsNormalValue_OutsideTheLimits()
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.NormalValue = 25m;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Contains("The setting to go back to must be between the lowest and the highest setting.", problems);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Check_ReportsEmptyIntent(string intent)
    {
        var adjustment = HeatPumpAdjustment();
        adjustment.Intent = intent;

        var (problems, _) = CheckAdjustment(adjustment, ValidHome());

        Assert.Contains("The adjustment needs an intent, the user's purpose in one sentence.", problems);
    }

    [Fact]
    public void Check_AcceptsReadyBy_WithReadyAtLeastInsideTheLimits()
    {
        var adjustment = WaterHeaterAdjustment();

        var (problems, _) = CheckAdjustment(adjustment, WaterHeaterHome());

        Assert.Empty(problems);
    }

    [Theory]
    [InlineData("6:30")]
    [InlineData("24:00")]
    [InlineData("noon")]
    public void Check_ReportsReadyBy_ThatIsNotATime(string time)
    {
        var adjustment = WaterHeaterAdjustment();
        adjustment.ReadyBy = ["06:30", time];

        var (problems, _) = CheckAdjustment(adjustment, WaterHeaterHome());

        Assert.Contains($"{time} is not a time. Write it as HH:mm, such as 06:30.", problems);
    }

    [Fact]
    public void Check_ReportsReadyBy_GivenTwice()
    {
        var adjustment = WaterHeaterAdjustment();
        adjustment.ReadyBy = ["06:30", "06:30"];

        var (problems, _) = CheckAdjustment(adjustment, WaterHeaterHome());

        Assert.Contains("A ready-by time can be given only once.", problems);
    }

    [Fact]
    public void Check_ReportsReadyBy_MoreThanSix()
    {
        var adjustment = WaterHeaterAdjustment();
        adjustment.ReadyBy = ["05:00", "06:00", "07:00", "08:00", "09:00", "10:00", "11:00"];

        var (problems, _) = CheckAdjustment(adjustment, WaterHeaterHome());

        Assert.Contains("Ready by can hold at most 6 times.", problems);
    }

    [Fact]
    public void Check_ReportsReadyBy_WithoutReadyAtLeast()
    {
        var adjustment = WaterHeaterAdjustment();
        adjustment.ReadyAtLeast = null;

        var (problems, _) = CheckAdjustment(adjustment, WaterHeaterHome());

        Assert.Contains("The ready-by times need readyAtLeast, the setting the device must have before each one.", problems);
    }

    [Fact]
    public void Check_ReportsReadyAtLeast_WithoutReadyBy()
    {
        var adjustment = WaterHeaterAdjustment();
        adjustment.ReadyBy = [];

        var (problems, _) = CheckAdjustment(adjustment, WaterHeaterHome());

        Assert.Contains("readyAtLeast is set but there are no ready-by times. Give the times, or leave it out.", problems);
    }

    [Fact]
    public void Check_ReportsReadyAtLeast_OutsideTheLimits()
    {
        var adjustment = WaterHeaterAdjustment();
        adjustment.ReadyAtLeast = 65m;

        var (problems, _) = CheckAdjustment(adjustment, WaterHeaterHome());

        Assert.Contains("The setting to be ready at must be between the lowest and the highest setting.", problems);
    }

    [Fact]
    public void Check_AcceptsTheWaterHeaterAsItsOwnGuard_WhenItReportsItsTemperature()
    {
        var adjustment = WaterHeaterAdjustment();
        adjustment.GuardSensorIds = ["water_heater.tank"];
        adjustment.GuardBelow = 30m;

        var (problems, _) = CheckAdjustment(adjustment, WaterHeaterHome());

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_RefusesASwitchAsGuard_EvenOnAWaterHeaterAdjustment()
    {
        var home = HomeWith(WaterHeater(), Device("switch.floor_heat"));
        var adjustment = WaterHeaterAdjustment();
        adjustment.GuardSensorIds = ["switch.floor_heat"];
        adjustment.GuardBelow = 30m;

        var (problems, _) = CheckAdjustment(adjustment, home);

        Assert.Contains("switch.floor_heat is not a temperature sensor.", problems);
    }

    // A water tank that has no current_temperature reading cannot guard itself.
    [Fact]
    public void Check_RefusesTheDeviceAsGuard_WhenItReportsNoTemperature()
    {
        var home = HomeWith(WaterHeater(currentTemperature: null));
        var adjustment = WaterHeaterAdjustment();
        adjustment.GuardSensorIds = ["water_heater.tank"];
        adjustment.GuardBelow = 30m;

        var (problems, _) = CheckAdjustment(adjustment, home);

        Assert.Contains("water_heater.tank is not a temperature sensor.", problems);
    }

    static Adjustment WaterHeaterAdjustment()
    {
        return new Adjustment
        {
            EntityId = "water_heater.tank",
            MinValue = 35m,
            MaxValue = 60m,
            ReadyBy = ["06:30", "18:00"],
            ReadyAtLeast = 45m,
            Intent = "Keep the hot water ready for the morning and evening."
        };
    }

    static HomeSnapshot WaterHeaterHome()
    {
        return HomeWith(WaterHeater());
    }

    // A water tank that reports its setting, its own temperature and the range it allows.
    static HomeDevice WaterHeater(decimal? currentTemperature = 47m)
    {
        return new HomeDevice
        {
            EntityId = "water_heater.tank",
            Name = "Hot water tank",
            Domain = "water_heater",
            State = "electric",
            TargetTemperature = 48m,
            CurrentTemperature = currentTemperature,
            MinTemperature = 30m,
            MaxTemperature = 60m
        };
    }

    // The limits and guard are read from the home, so the helpers below build small homes for each case.
    static Adjustment HeatPumpAdjustment()
    {
        return new Adjustment
        {
            EntityId = "climate.luftvarmepump",
            MinValue = 17m,
            MaxValue = 21m,
            GuardSensorIds = ["sensor.vardagsrum", "sensor.sovrum"],
            GuardBelow = 20m,
            Intent = "Save money when electricity is most expensive."
        };
    }

    static HomeSnapshot ValidHome()
    {
        return HomeWith(HeatPump(), Sensor("sensor.vardagsrum"), Sensor("sensor.sovrum"));
    }

    static HomeSnapshot HomeWith(params HomeDevice[] devices)
    {
        return new HomeSnapshot { Unassigned = devices.ToList() };
    }

    // A heat pump that reports its target, its current temperature and the range it allows.
    static HomeDevice HeatPump(decimal? min = 16m, decimal? max = 30m, bool isProtected = false)
    {
        return new HomeDevice
        {
            EntityId = "climate.luftvarmepump",
            Name = "Luftvärmepump",
            Domain = "climate",
            State = "heat",
            TargetTemperature = 21m,
            CurrentTemperature = 21.5m,
            MinTemperature = min,
            MaxTemperature = max,
            IsProtected = isProtected
        };
    }

    static HomeDevice Sensor(string entityId, string deviceClass = "temperature")
    {
        return Device(entityId, "sensor", deviceClass);
    }

    static HomeDevice Device(string entityId, string? domain = null, string? deviceClass = null)
    {
        var entityDomain = domain ?? entityId[..entityId.IndexOf('.')];
        return new HomeDevice
        {
            EntityId = entityId,
            Name = entityId,
            Domain = entityDomain,
            State = "off",
            DeviceClass = deviceClass
        };
    }

    static (List<string> Problems, List<string> Warnings) CheckAdjustment(Adjustment adjustment, HomeSnapshot home)
    {
        // The validator is the entry point the app uses, so the check goes through it too.
        return InstructionValidator.Check(new Instruction { Adjustment = adjustment }, home);
    }
}
