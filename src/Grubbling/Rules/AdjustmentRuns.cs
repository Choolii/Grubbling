namespace Grubbling.Rules;

// An adjustment for a device that the day plan switches on for runs, and off in between. Such as a heat pump in a sauna
// cabin that keeps it dry: it may heat at most 45 minutes at a time, or 120 in the cheap hours. During a run the device
// is set to the step's value, inside the adjustment's lowest and highest setting.
public sealed class AdjustmentRuns
{
    // Shortest and longest run the user may ask for, in minutes. A day plan pass runs once a minute, so a shorter run
    // could not be kept, and a longer one is no longer a limit.
    public const int MinMinutes = 10;

    public const int MaxAllowedMinutes = 480;

    // The pause between two runs. Without it two runs back to back would be one long run.
    public static readonly TimeSpan Rest = TimeSpan.FromMinutes(15);

    // The mode the device runs in, such as heat. Off is the mode between runs.
    public string OnMode { get; set; } = string.Empty;

    // The longest run, in minutes.
    public int MaxMinutes { get; set; }

    // The longest run inside the hours the day plan calls cheap. Null when a cheap hour allows no longer run.
    public int? CheapMaxMinutes { get; set; }

    // How long a run may last: the cheap limit when the run lies in a cheap stretch, else the normal one.
    public TimeSpan LimitFor(bool cheap)
    {
        var minutes = cheap && CheapMaxMinutes is { } longer ? longer : MaxMinutes;
        return TimeSpan.FromMinutes(minutes);
    }
}
