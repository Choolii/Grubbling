using Grubbling.HomeModel;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

// An adjustment that switches its device on for runs: a sauna's heat pump that keeps the cabin at 16 °C or more.
public sealed class AdjustmentRunChecksTests
{
    [Fact]
    public void ASaunaWithRuns_IsAccepted()
    {
        Assert.Empty(Problems(Sauna()));
    }

    [Fact]
    public void ACheapLimitShorterThanTheNormalOne_IsRefused()
    {
        var adjustment = Sauna();
        adjustment.Runs!.CheapMaxMinutes = 30;

        Assert.Contains("cheapMaxMinutes must be at least maxMinutes and at most 480.", Problems(adjustment));
    }

    [Fact]
    public void ARunTooShortToKeep_IsRefused()
    {
        var adjustment = Sauna();
        adjustment.Runs!.MaxMinutes = 5;

        Assert.Contains("maxMinutes must be between 10 and 480.", Problems(adjustment));
    }

    [Fact]
    public void OffAsTheModeToRunIn_IsRefused()
    {
        var adjustment = Sauna();
        adjustment.Runs!.OnMode = "off";

        Assert.Contains(Problems(adjustment), problem => problem.StartsWith("'off' is not a mode to run in.", StringComparison.Ordinal));
    }

    [Fact]
    public void Runs_NeedATemperatureToKeep()
    {
        var adjustment = Sauna();
        adjustment.GuardSensorIds = [];
        adjustment.GuardBelow = null;

        Assert.Contains("Runs need a temperature to keep, guardBelow, and the sensor that reads it.", Problems(adjustment));
    }

    [Fact]
    public void ASettingBelowTheFloor_IsRefused()
    {
        var adjustment = Sauna();
        adjustment.MinValue = 12m;

        Assert.Contains("The lowest setting must be at least guardBelow, so a run lifts the room over it.", Problems(adjustment));
    }

    [Fact]
    public void ReadyByTimes_AreRefused()
    {
        var adjustment = Sauna();
        adjustment.ReadyBy = ["06:30"];
        adjustment.ReadyAtLeast = 18m;

        Assert.Contains("Runs have no ready-by times. Leave readyBy out.", Problems(adjustment));
    }

    [Fact]
    public void AWaterHeater_CannotRunInTurns()
    {
        var adjustment = Sauna();
        adjustment.EntityId = "water_heater.tank";
        var tank = new HomeDevice { EntityId = "water_heater.tank", Name = "Tank", Domain = "water_heater", State = "eco" };

        var problems = Problems(adjustment, tank);

        Assert.Contains("water_heater.tank cannot run in turns. Runs need a climate device or a switch.", problems);
    }

    // A heater on a plug keeps the cabin warm the same way. It is only turned on and off, so it has no modes.
    [Fact]
    public void AHeaterOnAPlug_CanRunInTurns()
    {
        var (adjustment, heater) = Heater();

        Assert.Empty(Problems(adjustment, heater));
    }

    [Fact]
    public void AHeaterOnAPlug_RunsInTheModeOn()
    {
        var (adjustment, heater) = Heater();
        adjustment.Runs!.OnMode = "heat";

        Assert.Contains("A switch runs in the mode 'on'.", Problems(adjustment, heater));
    }

    static (Adjustment Adjustment, HomeDevice Heater) Heater()
    {
        var adjustment = Sauna();
        adjustment.EntityId = "switch.bastu_element";
        adjustment.Runs!.OnMode = "on";
        var heater = new HomeDevice { EntityId = "switch.bastu_element", Name = "Bastu element", Domain = "switch", State = "off" };
        return (adjustment, heater);
    }

    static Adjustment Sauna()
    {
        return new Adjustment
        {
            EntityId = "climate.bastu_ac",
            MinValue = 16m,
            MaxValue = 22m,
            GuardSensorIds = ["sensor.bastu"],
            GuardBelow = 16m,
            Intent = "Keep the cabin warm enough that no damp forms.",
            Runs = new AdjustmentRuns { OnMode = "heat", MaxMinutes = 45, CheapMaxMinutes = 120 }
        };
    }

    static List<string> Problems(Adjustment adjustment, HomeDevice? device = null)
    {
        var heatPump = new HomeDevice
        {
            EntityId = "climate.bastu_ac",
            Name = "Bastu AC",
            Domain = "climate",
            State = "off",
            MinTemperature = 8m,
            MaxTemperature = 30m
        };

        var sensor = new HomeDevice { EntityId = "sensor.bastu", Name = "Bastu", Domain = "sensor", State = "17.2", DeviceClass = "temperature" };
        var home = new HomeSnapshot { Unassigned = [device ?? heatPump, sensor] };

        var (problems, _) = InstructionValidator.Check(new Instruction { Adjustment = adjustment }, home);
        return problems;
    }
}
