namespace Grubbling.Rules;

// "This device must run this long before these times, as cheaply as possible." The planner (M4) does the scheduling.
public sealed class Goal
{
    public string? EntityId { get; set; }

    // Hours the device must run before each ReadyBy time. The validator allows 0.25 to 12.
    public decimal RunHours { get; set; }

    // True when the device runs once per deadline, in one unbroken block of RunHours. An appliance with a program, such as
    // a dishwasher, must never be split or stopped early, so it is set for those.
    public bool OneRun { get; set; }

    // Local times in HH:mm, such as 06:30.
    public List<string>? ReadyBy { get; set; }

    // Null means every day.
    public List<string>? Days { get; set; }
}
