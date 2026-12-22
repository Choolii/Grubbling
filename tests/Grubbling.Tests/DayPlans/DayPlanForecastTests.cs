using Grubbling.DayPlans;
using Grubbling.Prices;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The forecast as the AI reads it: one coarse line per day after the published prices, next to the forecast's own today.
public sealed class DayPlanForecastTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    static readonly DateOnly Friday = new(2026, 11, 6);
    static readonly DateOnly Saturday = new(2026, 11, 7);
    static readonly DateOnly Sunday = new(2026, 11, 8);

    [Fact]
    public void OnlyDaysAfterThePublishedPrices_AreForecast()
    {
        var forecast = Forecast([.. Day(Friday, 100m), .. Day(Saturday, 120m), .. Day(Sunday, 200m)]);

        var input = DayPlanForecast.Of(forecast, Zone, Friday, lastPublishedDay: Saturday);

        Assert.NotNull(input);
        var day = Assert.Single(input.Days);
        Assert.Equal(Sunday, day.Date);
        Assert.Equal(200m, day.Average);
        Assert.Equal(100m, input.TodayAverage);
        Assert.Equal("öre/kWh", input.Unit);
        Assert.Equal("SpotNord", input.Source);
    }

    [Fact]
    public void ADay_HasItsRange_AndItsCheapestAndDearestHour()
    {
        var sunday = Day(Sunday, 100m);
        sunday[3] = sunday[3] with { Price = 40m };
        sunday[18] = sunday[18] with { Price = 300m };
        var forecast = Forecast([.. Day(Friday, 100m), .. sunday]);

        var day = Assert.Single(DayPlanForecast.Of(forecast, Zone, Friday, lastPublishedDay: Saturday)!.Days);

        Assert.Equal("03", day.CheapestHour);
        Assert.Equal("18", day.DearestHour);
        Assert.Equal(90m, day.Low);
        Assert.Equal(110m, day.High);
    }

    [Fact]
    public void WithoutPointsForToday_ThereIsNothingToCompareWith()
    {
        var forecast = Forecast([.. Day(Sunday, 100m)]);

        Assert.Null(DayPlanForecast.Of(forecast, Zone, Friday, lastPublishedDay: Saturday));
    }

    [Fact]
    public void WhenEveryForecastDayIsPublished_ThereIsNoForecast()
    {
        var forecast = Forecast([.. Day(Friday, 100m), .. Day(Saturday, 120m)]);

        Assert.Null(DayPlanForecast.Of(forecast, Zone, Friday, lastPublishedDay: Saturday));
    }

    static PriceForecast Forecast(List<ForecastPoint> points)
    {
        return new PriceForecast(PriceForecastSource.SpotNord("SE3"), points);
    }

    // 24 hourly points from local midnight, each with a range of 10 under and 10 over.
    static List<ForecastPoint> Day(DateOnly date, decimal price)
    {
        var midnight = PriceTime.LocalToUtc(Zone, date.ToDateTime(TimeOnly.MinValue))!.Value;
        return Enumerable.Range(0, 24)
            .Select(hour => new ForecastPoint(midnight.AddHours(hour), price, price - 10m, price + 10m))
            .ToList();
    }
}
