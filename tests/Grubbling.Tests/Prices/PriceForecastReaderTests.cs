using Grubbling.Prices;
using Xunit;

namespace Grubbling.Tests.Prices;

// A forecast answer is read by the field names its source names, so another service needs other names, not other code.
public sealed class PriceForecastReaderTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public void SpotNordPoints_AreReadWithTheirRange()
    {
        const string json = """
            {"zone":3,"points":[
              {"start":"2026-11-26T00:00:00+01:00","end":"2026-11-26T00:15:00+01:00","priceOre":184.48,"lowOre":153.43,"highOre":190.21,"isActual":false}
            ]}
            """;

        var point = Assert.Single(PriceForecastReader.Read(json, PriceForecastSource.SpotNord("SE3"), Zone));

        Assert.Equal(new DateTimeOffset(2026, 11, 25, 23, 0, 0, TimeSpan.Zero), point.StartUtc);
        Assert.Equal(184.48m, point.Price);
        Assert.Equal(153.43m, point.Low);
        Assert.Equal(190.21m, point.High);
    }

    [Fact]
    public void AServiceWithoutARange_GivesThePriceAsBothEnds()
    {
        var source = new PriceForecastSource { PointsField = "data", StartField = "time", PriceField = "value" };
        const string json = """{"data":[{"time":"2026-11-26T00:00:00Z","value":0.42}]}""";

        var point = Assert.Single(PriceForecastReader.Read(json, source, Zone));

        Assert.Equal(0.42m, point.Low);
        Assert.Equal(0.42m, point.High);
    }

    [Fact]
    public void APointThatCannotBeRead_IsSkipped()
    {
        const string json = """
            {"points":[
              {"start":"not a time","priceOre":1},
              {"start":"2026-11-26T00:00:00+01:00","priceOre":"cheap"},
              {"start":"2026-11-26T00:15:00+01:00","priceOre":2}
            ]}
            """;

        var point = Assert.Single(PriceForecastReader.Read(json, PriceForecastSource.SpotNord("SE3"), Zone));

        Assert.Equal(2m, point.Price);
    }

    [Fact]
    public void AnAnswerWithoutThePointsList_GivesNoPoints()
    {
        Assert.Empty(PriceForecastReader.Read("""{"other":[]}""", PriceForecastSource.SpotNord("SE3"), Zone));
        Assert.Empty(PriceForecastReader.Read("[]", PriceForecastSource.SpotNord("SE3"), Zone));
    }
}
