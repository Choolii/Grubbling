namespace Grubbling.Outlook;

// The AI's look at the coming days, from the published prices and the price forecast, such as "the weekend looks clearly
// cheaper". It changes no device: the day plan reads it, and the Home tab shows it. Day is the local day it was made for.
// LastPriceDay is the last day with published prices when it was made, so new prices make a new one. Kept in
// daysahead.json, newest only.
public sealed record DaysAhead(
    DateOnly Day,
    DateTimeOffset MadeAtUtc,
    string Trigger,
    string Summary,
    List<DayAhead> Days,
    bool FromAi,
    string? ModelName,
    DateOnly LastPriceDay);

// One coming day. Kind is one of DayAheadKinds. Published says the day's prices are out, so it is known, not guessed.
// Sure is the AI's own judgment of a forecast day: false when the forecast's range is wide. A published day is always sure.
public sealed record DayAhead(DateOnly Date, string Kind, string Note, bool Sure, bool Published);

public static class DayAheadKinds
{
    public const string Cheap = "cheap";

    public const string Normal = "normal";

    public const string Expensive = "expensive";

    public static bool IsKnown(string? kind)
    {
        return kind is Cheap or Normal or Expensive;
    }
}
