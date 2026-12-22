using Grubbling.Checks;
using Xunit;

namespace Grubbling.Tests.Checks;

public sealed class RunSavingTests
{
    [Fact]
    public void Of_IsTheWindowAverageMinusThePaidAverage_TimesHoursAndDraw()
    {
        // Paid 0.60 for two hours by a 1.5 kW device, when the window averages 1.15: (1.15 - 0.60) x 2 x 1.5.
        var saved = RunSaving.Of(2m, 0.60m, 1.15m, 1.5m, "SEK/kWh");

        Assert.Equal(1.65m, saved);
    }

    [Fact]
    public void Of_IsNegative_WhenTheRunPaidMoreThanAnAverageTime()
    {
        var saved = RunSaving.Of(2m, 1.20m, 0.80m, 1.0m, "SEK/kWh");

        Assert.Equal(-0.80m, saved);
    }

    [Fact]
    public void Of_IsNull_WithoutPowerKw()
    {
        Assert.Null(RunSaving.Of(2m, 0.60m, 1.15m, null, "SEK/kWh"));
    }

    [Fact]
    public void Of_IsNull_WhenAPriceIsUnknown()
    {
        Assert.Null(RunSaving.Of(2m, null, 1.15m, 1.5m, "SEK/kWh"));
        Assert.Null(RunSaving.Of(2m, 0.60m, null, 1.5m, "SEK/kWh"));
    }

    [Fact]
    public void Of_IsNull_WhenTheUnitIsNotPerKilowattHour()
    {
        // Like RunCost, a plain "SEK" cannot be turned into money from a draw.
        Assert.Null(RunSaving.Of(2m, 0.60m, 1.15m, 1.5m, "SEK"));
        Assert.Null(RunSaving.Of(2m, 0.60m, 1.15m, 1.5m, null));
    }
}
