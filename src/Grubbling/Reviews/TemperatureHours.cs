using System.Globalization;
using Grubbling.HomeAssistant;
using Grubbling.Rules;

namespace Grubbling.Reviews;

// The lowest and the highest reading of a device in one hour of the day.
public sealed record HourTemperature(decimal Low, decimal High);

// The device's own temperature through one local day, for the lessons. Each hour that has a reading gets its lowest and
// highest one, keyed "HH" in the home's zone. A state counts for the day it was written on, so a reading from the day
// before is left out. Pure.
public static class TemperatureHours
{
    public static Dictionary<string, HourTemperature> Of(List<EntityState> history, DateOnly day, TimeZoneInfo zone)
    {
        var readings = new Dictionary<string, List<decimal>>();
        foreach (var state in history)
        {
            if (ReviewClock.LocalDay(state.LastTouched, zone) != day || DeviceReadings.NumberOf(state) is not { } value)
            {
                continue;
            }

            var hour = TimeZoneInfo.ConvertTime(state.LastTouched, zone).ToString("HH", CultureInfo.InvariantCulture);
            if (!readings.ContainsKey(hour))
            {
                readings[hour] = [];
            }

            readings[hour].Add(value);
        }

        // Sorted by hour, so the lessons read the day in order.
        var hours = new Dictionary<string, HourTemperature>();
        foreach (var hour in readings.Keys.OrderBy(key => key, StringComparer.Ordinal))
        {
            hours[hour] = new HourTemperature(readings[hour].Min(), readings[hour].Max());
        }

        return hours;
    }
}
