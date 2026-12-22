namespace Grubbling.DayPlans;

// The shape the day plan prompt asks for. Every field may be left out, so each one is checked after reading (see DayPlanChecks).
public sealed class DayPlanReply
{
    public string? Outlook { get; set; }

    public List<DayPlanStepReply?>? Steps { get; set; }

    public List<DayPlanWatchReply?>? Watch { get; set; }

    public List<DayPlanPeriodReply?>? Periods { get; set; }
}

public sealed class DayPlanStepReply
{
    public string? InstructionId { get; set; }

    // "yyyy-MM-dd" in the home's zone, and "HH:mm" for the times.
    public string? Date { get; set; }

    public string? Start { get; set; }

    public string? End { get; set; }

    public decimal? Value { get; set; }

    public string? Reason { get; set; }
}

public sealed class DayPlanWatchReply
{
    public string? EntityId { get; set; }

    public decimal? Below { get; set; }

    public decimal? Above { get; set; }

    public string? Reason { get; set; }
}

public sealed class DayPlanPeriodReply
{
    // "yyyy-MM-dd" in the home's zone, and "HH:mm" for the times, as for a step.
    public string? Date { get; set; }

    public string? Start { get; set; }

    public string? End { get; set; }

    // "expensive" or "cheap".
    public string? Kind { get; set; }
}
