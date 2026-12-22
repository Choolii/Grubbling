namespace Grubbling.DayPlans;

// Checks the AI's periods for the price chart. A period that breaks a rule is dropped without a word: nothing is
// adjusted by it, so there is no step to strike. Pure.
public static class DayPlanPeriodChecks
{
    public const int MaxPeriods = 6;

    public static List<DayPlanPeriod> Check(List<ReadPeriod> items, PeriodFacts facts)
    {
        var kept = new List<DayPlanPeriod>();
        foreach (var item in items)
        {
            if (kept.Count == MaxPeriods)
            {
                break;
            }

            var period = Keep(item, facts, kept);
            if (period is not null)
            {
                kept.Add(period);
            }
        }

        return kept;
    }

    // Returns the period as it is kept, or null when a rule drops it. The rules run in the order they are read.
    static DayPlanPeriod? Keep(ReadPeriod item, PeriodFacts facts, List<DayPlanPeriod> kept)
    {
        var kind = KindOf(item.Kind);
        if (kind is null)
        {
            return null;
        }

        var date = DayPlanTimes.DateOf(item.Date);
        var tomorrow = facts.Today.AddDays(1);
        if (date is null || (date != facts.Today && date != tomorrow))
        {
            return null;
        }

        // Tomorrow's prices come out in the afternoon. A period for tomorrow without them has nothing to be marked against.
        if (date == tomorrow && !facts.Input.Prices.Any(day => day.Date == tomorrow))
        {
            return null;
        }

        if (DayPlanTimes.SpanOf(item.Date, item.Start, item.End, facts.Zone) is not { } span)
        {
            return null;
        }

        var (start, end) = span;
        if (end <= start)
        {
            return null;
        }

        if (kept.Any(other => start < other.EndUtc && end > other.StartUtc))
        {
            return null;
        }

        return new DayPlanPeriod(start, end, kind);
    }

    // The kind as the chart knows it, or null for a kind it does not know.
    static string? KindOf(string? text)
    {
        var kind = text?.Trim().ToLowerInvariant();
        return kind switch
        {
            DayPlanKinds.Expensive => DayPlanKinds.Expensive,
            DayPlanKinds.Cheap => DayPlanKinds.Cheap,
            _ => null
        };
    }
}

// What the period checks need: the AI's input (its prices), today's local date and the home's zone.
public sealed record PeriodFacts(DayPlanInput Input, DateOnly Today, TimeZoneInfo Zone);
