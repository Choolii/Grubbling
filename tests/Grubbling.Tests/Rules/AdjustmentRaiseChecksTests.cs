using Grubbling.HomeModel;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

// A number that may only go up slowly, such as a heat pump's offset. The raise is checked when the adjustment is saved.
public sealed class AdjustmentRaiseChecksTests
{
    const string Number = "number.space_heating_temperature_control";
    const string Sensor = "sensor.indoor";

    [Fact]
    public void AValidRaise_HasNoProblems()
    {
        Assert.Empty(Problems(NumberAdjustment(new AdjustmentRaise { Step = 1, EveryMinutes = 20 })));
    }

    [Fact]
    public void AStepOfZero_IsRefused()
    {
        var adjustment = NumberAdjustment(new AdjustmentRaise { Step = 0, EveryMinutes = 20 });

        Assert.Contains("raise.step must be more than 0.", Problems(adjustment));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(300)]
    public void EveryMinutesOutsideTheLimits_IsRefused(int everyMinutes)
    {
        var adjustment = NumberAdjustment(new AdjustmentRaise { Step = 1, EveryMinutes = everyMinutes });

        Assert.Contains("raise.everyMinutes must be between 5 and 240.", Problems(adjustment));
    }

    [Fact]
    public void AMaxValueOutsideTheNumbersRange_IsRefused()
    {
        var adjustment = NumberAdjustment(new AdjustmentRaise { Step = 1, EveryMinutes = 20 });
        adjustment.MaxValue = 12;

        Assert.Contains(Problems(adjustment), problem => problem.Contains("outside the range"));
    }

    [Fact]
    public void ARaiseOnASwitch_IsRefused()
    {
        var adjustment = new Adjustment
        {
            EntityId = "input_boolean.high_price_mode",
            OnWhenExpensive = true,
            Intent = "Always over 6 kr/kWh.",
            Raise = new AdjustmentRaise { Step = 1, EveryMinutes = 20 }
        };

        Assert.Contains("A switch has no setting to raise slowly. Leave raise out.", Problems(adjustment, SwitchDevice()));
    }

    static Adjustment NumberAdjustment(AdjustmentRaise raise)
    {
        return new Adjustment
        {
            EntityId = Number,
            MinValue = 0,
            MaxValue = 10,
            NormalValue = 0,
            GuardSensorIds = [Sensor],
            GuardBelow = null,
            Intent = "Store heat at night when the next day is expensive.",
            Raise = raise
        };
    }

    static HomeDevice NumberDevice()
    {
        return new HomeDevice
        {
            EntityId = Number,
            Name = "Temperature Control",
            Domain = "number",
            State = "0",
            TargetTemperature = 0,
            MinTemperature = -10,
            MaxTemperature = 10
        };
    }

    static HomeDevice IndoorSensor()
    {
        return new HomeDevice
        {
            EntityId = Sensor,
            Name = "Indoor",
            Domain = "sensor",
            DeviceClass = "temperature",
            State = "20.5"
        };
    }

    static HomeDevice SwitchDevice()
    {
        return new HomeDevice { EntityId = "input_boolean.high_price_mode", Name = "High price mode", Domain = "input_boolean", State = "off" };
    }

    static List<string> Problems(Adjustment adjustment, HomeDevice? device = null)
    {
        var home = new HomeSnapshot { Unassigned = [device ?? NumberDevice(), IndoorSensor()] };
        var (problems, _) = InstructionValidator.Check(new Instruction { Adjustment = adjustment }, home);
        return problems;
    }
}
