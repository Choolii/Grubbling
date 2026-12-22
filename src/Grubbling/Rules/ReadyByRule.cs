using System.Globalization;
using Grubbling.Prices;

namespace Grubbling.Rules;

// The ready-by rule: the device must be at ReadyAtLeast or more in the lead window before each ready-by time. Code owns it,
// because hot water at a set time is a hard limit, not something the AI may weigh. Pure.
public static class ReadyByRule
{
    // About the time a tank needs to heat from cold. On the user's tank 23 to 48 °C took about an hour, so two hours leaves room.
    public static readonly TimeSpan ReadyLead = TimeSpan.FromHours(2);

    public const int MaxTimes = 6;

    const string TimeFormat = "HH:mm";

    public static bool IsTime(string? text)
    {
        return TimeOnly.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    // The sentence that says why a device may not be lowered over this span, or null when it may. The span is
    // [startUtc, endUtc). A point in time is a span that starts and ends at the same moment, which is how a running
    // lowering is checked: it is ended on the first pass after its lead window opens.
    public static string? Problem(
        List<string>? readyBy,
        decimal? readyAtLeast,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        decimal value,
        TimeZoneInfo zone)
    {
        if (readyAtLeast is not { } atLeast || value >= atLeast)
        {
            return null;
        }

        // A span cannot cross midnight, so the ready times of its own day and of the day after are the ones it can reach.
        var day = PriceTime.DateOf(startUtc, zone);
        foreach (var text in readyBy ?? [])
        {
            if (!TimeOnly.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
            {
                continue;
            }

            for (var dayOffset = 0; dayOffset <= 1; dayOffset++)
            {
                if (PriceTime.LocalToUtc(zone, day.AddDays(dayOffset).ToDateTime(clock)) is not { } readyUtc)
                {
                    continue;
                }

                if (Covers(startUtc, endUtc, readyUtc))
                {
                    return Sentence(atLeast, text);
                }
            }
        }

        return null;
    }

    // The lead window is [ready minus the lead, ready]. The span is in it when it starts by the ready time and ends after
    // the window opens, so a span that ends exactly when the window opens does not count.
    static bool Covers(DateTimeOffset startUtc, DateTimeOffset endUtc, DateTimeOffset readyUtc)
    {
        return startUtc <= readyUtc && endUtc > readyUtc - ReadyLead;
    }

    // "It holds the setting under 45 °C within 2 hours of 06:30, when it must be ready."
    static string Sentence(decimal atLeast, string readyText)
    {
        var hours = ReadyLead.TotalHours.ToString("0.##", CultureInfo.InvariantCulture);
        return $"It holds the setting under {Degrees(atLeast)} within {hours} hours of {readyText}, when it must be ready.";
    }

    static string Degrees(decimal value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture) + " °C";
    }
}
