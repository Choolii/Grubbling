using System.Globalization;
using Grubbling.Checks;
using Grubbling.Executor;
using Grubbling.Planner;

namespace Grubbling.Timeline;

// Each goal check is one deadline. Its title says whether the deadline was met, and its details say what the run cost.
public static class TimelineGoalEvents
{
    public static List<TimelineEvent> From(IEnumerable<GoalCheck> checks, TimeZoneInfo zone, Dictionary<string, string?> names)
    {
        return checks.Select(check => Of(check, zone, names)).ToList();
    }

    static TimelineEvent Of(GoalCheck check, TimeZoneInfo zone, Dictionary<string, string?> names)
    {
        var time = PlanText.Clock(check.DeadlineUtc, zone);
        var name = TimelineWords.NameOf(check.EntityId, names) ?? "The device";
        var ran = Hours(check.RanHours);
        var needed = Hours(check.NeededHours);

        var title = check.Met ? $"Deadline {time} met ✓" : $"Deadline {time} missed ✗";
        var why = check.Met
            ? $"{name} ran {ran} h, as needed."
            : $"{name} ran {ran} of {needed} h before the deadline.";

        return new TimelineEvent
        {
            TimeUtc = check.DeadlineUtc,
            Type = TimelineTypes.Check,
            Title = title,
            Why = why,
            EntityId = check.EntityId,
            InstructionId = check.InstructionId,
            Details = DetailsOf(check, ran, needed),
            Tint = check.Met ? TimelineTints.Good : TimelineTints.Bad
        };
    }

    static List<LogDetail> DetailsOf(GoalCheck check, string ran, string needed)
    {
        var details = new List<LogDetail>
        {
            new("Ran", $"{ran} h"),
            new("Needed", $"{needed} h")
        };

        if (check.AveragePrice is { } average)
        {
            details.Add(new LogDetail(check.CountsSun ? "Average price with your solar" : "Average price", PriceText(average, check.Unit)));
        }

        if (check.Cost is { } cost)
        {
            details.Add(new LogDetail("Cost", PriceText(cost, CurrencyOf(check.Unit))));
        }

        if (check.Saved is { } saved)
        {
            details.Add(new LogDetail("Saved", PriceText(saved, CurrencyOf(check.Unit))));
        }

        if (check.DryRun)
        {
            details.Add(new LogDetail("Mode", "dry run, nothing was switched"));
        }

        if (check.Overridden)
        {
            details.Add(new LogDetail("Changed by hand", "yes"));
        }

        if (check.Failures > 0)
        {
            details.Add(new LogDetail("Failed actions", check.Failures.ToString(CultureInfo.InvariantCulture)));
        }

        return details;
    }

    static string Hours(decimal hours)
    {
        return hours.ToString("0.##", CultureInfo.InvariantCulture);
    }

    static string PriceText(decimal value, string? unit)
    {
        var unitText = unit is null ? string.Empty : $" {unit}";
        return $"{PlanText.Price(value)}{unitText}";
    }

    // A cost is money, so the per kWh part of the price unit is dropped, as the review does.
    static string? CurrencyOf(string? unit)
    {
        return unit?.Replace("/kWh", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
    }
}
