namespace Grubbling.DayPlans;

// A stretch the AI itself calls expensive or cheap, as a person would mark it on the price graph. It is only shown on the
// chart: it changes no device. Kind is one of DayPlanKinds.
public sealed record DayPlanPeriod(DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Kind);

public static class DayPlanKinds
{
    public const string Expensive = "expensive";

    public const string Cheap = "cheap";
}
