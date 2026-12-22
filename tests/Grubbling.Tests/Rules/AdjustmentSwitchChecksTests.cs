using Grubbling.HomeModel;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

// A switch that is on when it is expensive: a high price mode that makes the home use less.
public sealed class AdjustmentSwitchChecksTests
{
    const string Mode = "input_boolean.acute_power_mode";

    [Fact]
    public void AHighPriceMode_IsAccepted_WithNoLimits()
    {
        Assert.Empty(Problems(HighPriceMode()));
    }

    [Fact]
    public void AHeatPump_CannotBeSwitchedOnWhenExpensive()
    {
        var adjustment = HighPriceMode();
        adjustment.EntityId = "climate.heat_pump";
        var heatPump = new HomeDevice { EntityId = "climate.heat_pump", Name = "Heat pump", Domain = "climate", State = "heat" };

        Assert.Contains(
            "climate.heat_pump cannot be switched on when it is expensive. It needs a switch or input_boolean.",
            Problems(adjustment, heatPump));
    }

    [Fact]
    public void AProtectedSwitch_IsRefused()
    {
        var device = new HomeDevice { EntityId = Mode, Name = "Akut hög el", Domain = "input_boolean", State = "off", IsProtected = true };

        Assert.NotEmpty(Problems(HighPriceMode(), device));
    }

    [Fact]
    public void ATemperatureGuard_IsRefused()
    {
        var adjustment = HighPriceMode();
        adjustment.GuardBelow = 20m;

        Assert.Contains("A switch has no temperature guard. Leave guardSensorIds, guardBelow and guardAbove out.", Problems(adjustment));
    }

    [Fact]
    public void Runs_AreRefused()
    {
        var adjustment = HighPriceMode();
        adjustment.Runs = new AdjustmentRuns { OnMode = "heat", MaxMinutes = 45 };

        Assert.Contains("A switch that is on when it is expensive has no runs. Leave runs out.", Problems(adjustment));
    }

    [Fact]
    public void AnIntent_IsNeeded()
    {
        var adjustment = HighPriceMode();
        adjustment.Intent = "";

        Assert.Contains("The adjustment needs an intent, the user's purpose in one sentence.", Problems(adjustment));
    }

    static Adjustment HighPriceMode()
    {
        return new Adjustment
        {
            EntityId = Mode,
            OnWhenExpensive = true,
            Intent = "Always over 6 kr/kWh, and during short, sharp price peaks."
        };
    }

    static HomeDevice Device()
    {
        return new HomeDevice { EntityId = Mode, Name = "Akut hög el", Domain = "input_boolean", State = "off" };
    }

    static List<string> Problems(Adjustment adjustment, HomeDevice? device = null)
    {
        var home = new HomeSnapshot { Unassigned = [device ?? Device()] };
        var (problems, _) = InstructionValidator.Check(new Instruction { Adjustment = adjustment }, home);
        return problems;
    }
}
