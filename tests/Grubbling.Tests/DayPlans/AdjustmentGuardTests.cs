using Grubbling.DayPlans;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The guard stops a lowering while a sensor is under its limit, and also when a sensor has no number, since unknown is unsafe.
public sealed class AdjustmentGuardTests
{
    [Fact]
    public void SensorsAboveTheLimit_GiveNoProblem()
    {
        Assert.Null(AdjustmentGuard.Problem([new GuardReading("Living room", 20.5m)], 19m));
    }

    [Fact]
    public void ASensorExactlyAtTheLimit_IsFine()
    {
        Assert.Null(AdjustmentGuard.Problem([new GuardReading("Living room", 19m)], 19m));
    }

    [Fact]
    public void ASensorUnderTheLimit_IsNamed_WithItsReading()
    {
        var problem = AdjustmentGuard.Problem([new GuardReading("Living room", 18.5m)], 19m);

        Assert.Equal("Living room is 18.5 °C, under 19 °C.", problem);
    }

    [Fact]
    public void OneSensorUnderTheLimit_IsEnough_EvenWhenAnotherIsFine()
    {
        var readings = new[] { new GuardReading("Bedroom", 21m), new GuardReading("Living room", 18m) };

        Assert.Equal("Living room is 18 °C, under 19 °C.", AdjustmentGuard.Problem(readings, 19m));
    }

    [Fact]
    public void AMissingSensor_CountsAsBreached()
    {
        Assert.Equal("A guard sensor has no reading.", AdjustmentGuard.Problem([new GuardReading("A guard sensor", null)], 19m));
    }

    [Fact]
    public void AnUnavailableSensor_CountsAsBreached()
    {
        // Unavailable has no number, so it reads as null, the same as a missing sensor.
        var problem = AdjustmentGuard.Problem([new GuardReading("Living room", null)], 19m);

        Assert.Equal("Living room has no reading.", problem);
    }

    [Fact]
    public void ARaise_IsStoppedBySensorOverTheUpperLimit_NotByOneAtIt()
    {
        Assert.Null(AdjustmentGuard.RaiseProblem([new GuardReading("Living room", 23m)], 23m));
        Assert.Equal("Living room is 23.5 °C, over 23 °C.", AdjustmentGuard.RaiseProblem([new GuardReading("Living room", 23.5m)], 23m));
        Assert.Equal("Hall has no reading.", AdjustmentGuard.RaiseProblem([new GuardReading("Hall", null)], 23m));
    }
}
