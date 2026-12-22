namespace Grubbling.Planner;

// The rule for a goal that must run in one go (Goal.OneRun). Pure.
public static class WholeRun
{
    // A run that comes up a minute short was on time. The planner starts a run a minute after it plans it, and Home
    // Assistant records states to the minute. The goal checks allow the same minute.
    static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(1);

    // A deadline is done only when one unbroken run reached the whole run. Several short runs that add up to it do not
    // count, because the program must not be split.
    public static bool Done(List<TimeBlock> runs, TimeSpan total)
    {
        return runs.Any(run => Length(run) >= total - Tolerance);
    }

    public static TimeSpan Length(TimeBlock run)
    {
        return run.EndUtc - run.StartUtc;
    }
}
