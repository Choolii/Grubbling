using Grubbling.HomeAssistant;
using Grubbling.Prices;
using Xunit;
using static Grubbling.Tests.Fakes.PriceFixtures;

namespace Grubbling.Tests.Prices;

// The service-response shape, against the official Nord Pool integration. Its answer maps each area to a list of
// { start, end, price }, and the price is per MWh, so the factor is 0.001.
public sealed class ServiceResponseReaderTests
{
    static readonly PriceRecipe NordPool = new()
    {
        Shape = PriceShapes.ServiceResponse,
        Description = "Prices for SE3 from the Nord Pool service.",
        Factor = 0.001m,
        ServiceResponse = new ServiceResponseShape
        {
            Domain = "nordpool",
            Service = "get_prices_for_date",
            Data = new Dictionary<string, System.Text.Json.JsonElement>(),
            Path = ["SE3"],
            Fields = new SlotFields { StartField = "start", EndField = "end", PriceField = "price", SlotMinutes = 60 }
        }
    };

    [Fact]
    public void Read_ReadsTheAreasList_AndScalesMwhToKwh()
    {
        var today = Answer("""
            { "SE3": [
              { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "price": 900.5 },
              { "start": "2026-11-06T01:00:00+01:00", "end": "2026-11-06T02:00:00+01:00", "price": 1200 }
            ] }
            """);

        var prices = PriceRecipeReader.Read(NordPool, new PriceInputs(Sensor("{}"), today, null), Stockholm, Friday);

        Assert.Equal(2, prices.Slots.Count);
        Assert.Equal(0.9005m, prices.Slots[0].Price);
        Assert.Equal(1.2m, prices.Slots[1].Price);
        Assert.Equal(FridayStartUtc, prices.Slots[0].StartUtc);
    }

    [Fact]
    public void Read_CombinesTodayAndTomorrowAnswers()
    {
        var today = Answer("""{ "SE3": [ { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "price": 900 } ] }""");
        var tomorrow = Answer("""{ "SE3": [ { "start": "2026-11-07T00:00:00+01:00", "end": "2026-11-07T01:00:00+01:00", "price": 1100 } ] }""");

        var prices = PriceRecipeReader.Read(NordPool, new PriceInputs(Sensor("{}"), today, tomorrow), Stockholm, Friday);

        Assert.Equal(2, prices.Slots.Count);
        Assert.Equal(FridayStartUtc.AddHours(24), prices.Slots[1].StartUtc);
    }

    [Fact]
    public void Read_ReturnsNoSlots_WhenTheAreaIsNotInTheAnswer()
    {
        var today = Answer("""{ "SE4": [ { "start": "2026-11-06T00:00:00+01:00", "end": "2026-11-06T01:00:00+01:00", "price": 900 } ] }""");

        var prices = PriceRecipeReader.Read(NordPool, new PriceInputs(Sensor("{}"), today, null), Stockholm, Friday);

        Assert.Empty(prices.Slots);
    }

    [Fact]
    public void Read_ReturnsNoSlots_WhenTheAnswerIsMissing()
    {
        var prices = PriceRecipeReader.Read(NordPool, new PriceInputs(Sensor("{}"), null, null), Stockholm, Friday);

        Assert.Empty(prices.Slots);
    }

    static System.Text.Json.JsonElement Answer(string json)
    {
        return Json(json);
    }
}
