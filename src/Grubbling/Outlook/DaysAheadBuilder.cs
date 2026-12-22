using System.Globalization;
using Grubbling.DayPlans;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Rules;

namespace Grubbling.Outlook;

// Builds what the AI reads to look at the coming days, and the days it may write about. Pure.
public static class DaysAheadBuilder
{
    const string NowFormat = "yyyy-MM-dd HH:mm";

    // Null when the forecast has no day after the published prices: then there is nothing to look ahead at.
    public static DaysAheadRequest? Build(
        DateTimeOffset nowUtc,
        TimeZoneInfo zone,
        PriceList prices,
        PriceForecast forecast,
        List<Instruction> adjustments,
        DaysAhead? earlier,
        Dictionary<string, QuotaStatus>? quotas = null)
    {
        var today = PriceTime.DateOf(nowUtc, zone);
        var days = DayPlanPrices.Days(prices, zone, today);
        var lastPriceDay = LastPriceDay(days, today);
        var forecastInput = DayPlanForecast.Of(forecast, zone, today, lastPriceDay);
        if (forecastInput is null)
        {
            return null;
        }

        var input = new DaysAheadInput(
            Now: TimeZoneInfo.ConvertTime(nowUtc, zone).ToString(NowFormat, CultureInfo.InvariantCulture),
            Prices: days,
            Forecast: forecastInput,
            Adjustments: adjustments.Select(instruction => DeviceOf(instruction, quotas, zone)).ToList(),
            Earlier: DaysAheadText.LookOf(earlier, today, zone));

        var span = new DaysAheadSpan(today, forecastInput.Days[^1].Date, lastPriceDay);
        return new DaysAheadRequest(input, span);
    }

    // The last day with published prices. Without one, today counts as the last, as the day plan does.
    public static DateOnly LastPriceDay(List<DayPrices> days, DateOnly today)
    {
        return days.Count == 0 ? today : days[^1].Date;
    }

    static DaysAheadDevice DeviceOf(Instruction instruction, Dictionary<string, QuotaStatus>? quotas, TimeZoneInfo zone)
    {
        var adjustment = instruction.Adjustment!;
        return new DaysAheadDevice(
            adjustment.EntityId ?? string.Empty,
            adjustment.Intent,
            DayPlanInputBuilder.QuotaOf(instruction, quotas, zone));
    }
}

// The input and the days the AI may write about.
public sealed record DaysAheadRequest(DaysAheadInput Input, DaysAheadSpan Span);
