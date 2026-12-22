using Grubbling.Planner;
using Xunit;

namespace Grubbling.Tests.Planner;

public sealed class PriceFingerprintTests
{
    static readonly DateTimeOffset Start = new(2026, 11, 6, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NoSensor_HasItsOwnFingerprint()
    {
        Assert.NotEqual(PriceFingerprint.Of(null), PriceFingerprint.Of(Prices(0.5m)));
    }

    [Fact]
    public void TheSamePrices_GiveTheSameFingerprint()
    {
        Assert.Equal(PriceFingerprint.Of(Prices(0.5m, 0.7m)), PriceFingerprint.Of(Prices(0.5m, 0.7m)));
    }

    [Fact]
    public void AChangedPrice_ChangesTheFingerprint_EvenWhenTheCountAndTheLastEndAreTheSame()
    {
        var before = PriceFingerprint.Of(Prices(0.5m, 0.7m));
        var after = PriceFingerprint.Of(Prices(0.5m, 0.9m));

        Assert.NotEqual(before, after);
    }

    [Fact]
    public void AnExtraSlot_ChangesTheFingerprint()
    {
        Assert.NotEqual(PriceFingerprint.Of(Prices(0.5m)), PriceFingerprint.Of(Prices(0.5m, 0.7m)));
    }

    static PriceList Prices(params decimal[] values)
    {
        var slots = values
            .Select((value, index) => new PriceSlot(Start.AddHours(index), Start.AddHours(index + 1), value))
            .ToList();

        return new PriceList(slots, "SEK/kWh");
    }
}
