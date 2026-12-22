using Grubbling.Rules;

namespace Grubbling.DayPlans;

// What the switcher does with one device that runs in turns, on this pass.
public enum RunOutcome
{
    Nothing,

    // Start the planned run.
    Start,

    // Start a short run, because the temperature is under the floor and no run is planned.
    StartSafety,

    // End the run: its step is over, it reached its limit, the place is warm enough, or the adjustment is no longer active.
    Stop,

    // A person changed the device during a run, so it is theirs now. The run is forgotten without a call.
    HandOver,

    // The device is on outside a run of Grubbling's, and the place is over the ceiling. Switch it off.
    SwitchOffWarm
}

// What the decision needs for one device now. Adjustment is null when its instruction is paused, deleted or no longer
// runs in turns. Step is the planned run that covers now. FloorProblem is the sentence that says the temperature is under
// the floor, or null when it is not. CeilingProblem is the sentence that says it is over the ceiling, guardAbove, or null.
// IsOn is the device's own state.
public sealed record RunSituation(
    string EntityId,
    Adjustment? Adjustment,
    DayPlanStep? Step,
    RunRecord? Record,
    bool Overridden,
    bool IsOn,
    string? FloorProblem,
    DateTimeOffset NowUtc,
    string? CeilingProblem = null);

// Decides what to do with a device that runs in turns. The limit and the rest are kept here too, not only in the plan's
// checks, so no plan, old or new, can make a run longer than the user allowed. Pure, so every row is tested on its own.
public static class RunDecision
{
    public static RunOutcome Decide(RunSituation situation)
    {
        var record = situation.Record;
        if (situation.Overridden)
        {
            return record is { IsOn: true } ? RunOutcome.HandOver : RunOutcome.Nothing;
        }

        if (record is { IsOn: true })
        {
            return Running(situation, record);
        }

        return Resting(situation, record);
    }

    static RunOutcome Running(RunSituation situation, RunRecord record)
    {
        var runs = situation.Adjustment?.Runs;
        if (runs is null)
        {
            return RunOutcome.Stop;
        }

        if (situation.NowUtc - record.SinceUtc >= runs.LimitFor(record.Cheap))
        {
            return RunOutcome.Stop;
        }

        // The place is warm enough. The sensors decide, not the device's own thermostat, which may not work.
        if (situation.CeilingProblem is not null)
        {
            return RunOutcome.Stop;
        }

        // A run code started by itself ends at its limit, not when a step ends.
        if (record.IsSafety)
        {
            return RunOutcome.Nothing;
        }

        return situation.Step is null ? RunOutcome.Stop : RunOutcome.Nothing;
    }

    static RunOutcome Resting(RunSituation situation, RunRecord? record)
    {
        if (situation.Adjustment?.Runs is null)
        {
            return RunOutcome.Nothing;
        }

        // A device whose own thermostat does not work heats at full power for as long as it is on, so it is switched off
        // over the ceiling, whoever switched it on. A person who switches it on by hand has it while the override lasts.
        if (situation.IsOn && situation.CeilingProblem is not null)
        {
            return RunOutcome.SwitchOffWarm;
        }

        if (record is not null && situation.NowUtc - record.SinceUtc < AdjustmentRuns.Rest)
        {
            return RunOutcome.Nothing;
        }

        if (situation.Step is not null)
        {
            return situation.CeilingProblem is null ? RunOutcome.Start : RunOutcome.Nothing;
        }

        // A device that is already on is left alone: a person is running it, or a call is still on its way.
        if (situation.FloorProblem is not null && !situation.IsOn)
        {
            return RunOutcome.StartSafety;
        }

        return RunOutcome.Nothing;
    }
}
