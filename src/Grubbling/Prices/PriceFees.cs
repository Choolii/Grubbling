using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Rules;

namespace Grubbling.Prices;

// Turns a price from the sensor or the forecast into what the home pays: with VAT, fees and the daytime grid fee. Pure.
public static class PriceFees
{
    public static decimal Of(decimal price, DateTimeOffset startUtc, EnergySettings settings, TimeZoneInfo zone)
    {
        var withVat = price * (1 + settings.VatPercent / 100);
        var total = withVat + settings.FeePerKwh;
        return IsDayFeeTime(startUtc, settings, zone) ? total + settings.DayFeePerKwh : total;
    }

    public static List<PriceSlot> Add(List<PriceSlot> slots, EnergySettings settings, TimeZoneInfo zone)
    {
        return slots
            .Select(slot => slot with { Price = Of(slot.Price, slot.StartUtc, settings, zone) })
            .ToList();
    }

    // The likely range moves with the price, so the forecast is as sure or unsure as before.
    public static List<ForecastPoint> Add(List<ForecastPoint> points, EnergySettings settings, TimeZoneInfo zone)
    {
        return points
            .Select(point => point with
            {
                Price = Of(point.Price, point.StartUtc, settings, zone),
                Low = Of(point.Low, point.StartUtc, settings, zone),
                High = Of(point.High, point.StartUtc, settings, zone)
            })
            .ToList();
    }

    static bool IsDayFeeTime(DateTimeOffset startUtc, EnergySettings settings, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(startUtc, zone);
        if (local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            return false;
        }

        var time = TimeOnly.FromDateTime(local.DateTime);
        return time >= ScheduleChecks.ParseClock(settings.DayFeeFrom) && time < ScheduleChecks.ParseClock(settings.DayFeeTo);
    }
}
