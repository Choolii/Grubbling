using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Rules;

namespace Grubbling.DayPlans;

// Checks the AI's steps against the limits that code owns. A step that breaks one is struck with its reason, and the rest
// of the plan is kept. The AI decides how much to change, code decides what is allowed. Pure.
public static class DayPlanStepChecks
{
    public static StepResult Check(List<ReadStep> steps, StepFacts facts)
    {
        var kept = new List<DayPlanStep>();
        var struck = new List<DayPlanStrike>();

        foreach (var step in steps)
        {
            var planned = Keep(step, facts, kept, out var problem);
            if (planned is null)
            {
                struck.Add(new DayPlanStrike(Summary(step), problem));
                continue;
            }

            kept.Add(planned);
        }

        return new StepResult(kept, struck);
    }

    // Returns the step as it is kept, or null with the reason in problem. The rules run in the order a person would read them.
    static DayPlanStep? Keep(ReadStep step, StepFacts facts, List<DayPlanStep> kept, out string problem)
    {
        var adjustment = facts.Input.Adjustments.FirstOrDefault(item => item.InstructionId == step.InstructionId);
        if (adjustment is null)
        {
            problem = "Not one of the active adjustments.";
            return null;
        }

        if (IsProtected(adjustment.EntityId, facts.Devices))
        {
            problem = $"{adjustment.EntityId} is protected, so Grubbling will not plan it.";
            return null;
        }

        // A switch has no setting, so its step needs no value. Any value the AI wrote is not used.
        var turnsOn = IsSwitch(adjustment);
        var value = turnsOn ? 0m : step.Value ?? 0m;
        var valueProblem = turnsOn ? null : ValueProblem(step.Value, adjustment);
        if (valueProblem is not null)
        {
            problem = valueProblem;
            return null;
        }

        var span = DayPlanTimes.SpanOf(step.Date, step.Start, step.End, facts.Zone);
        if (span is null)
        {
            problem = "The date or times are not valid.";
            return null;
        }

        var (start, end) = span.Value;
        if (end <= start)
        {
            problem = "It does not end after it starts.";
            return null;
        }

        if (end <= facts.NowUtc)
        {
            problem = "It ends in the past.";
            return null;
        }

        // Prices stop at the last slot, so nothing can be planned beyond it.
        if (end > facts.LastPriceUtc)
        {
            problem = "It lies beyond the last price.";
            return null;
        }

        // A step that is running now keeps its end. Its start moves to now, because the past cannot be changed.
        var from = Times.Later(start, facts.NowUtc);
        if (Overlaps(from, end, adjustment.EntityId, kept))
        {
            problem = "It overlaps an earlier step for the same device.";
            return null;
        }

        // A lowering that would be running in the lead window of a ready-by time is struck. A raise is kept.
        var readyProblem = ReadyByRule.Problem(adjustment.ReadyBy, adjustment.ReadyAtLeast, from, end, value, facts.Zone);
        if (readyProblem is not null)
        {
            problem = readyProblem;
            return null;
        }

        // A raise that is too fast would, for example, start a heat pump's immersion heater.
        var raiseProblem = adjustment.Raise is null ? null : DayPlanRaiseChecks.Problem(adjustment, from, value, kept, facts.NowUtc);
        if (raiseProblem is not null)
        {
            problem = raiseProblem;
            return null;
        }

        var cheap = false;
        if (adjustment.Runs is not null)
        {
            var run = DayPlanRunChecks.Check(adjustment, from, end, kept, facts.Periods ?? []);
            if (run.Problem is not null)
            {
                problem = run.Problem;
                return null;
            }

            cheap = run.Cheap;
        }

        // The AI picks the expensive stretches, code holds a switch that is on when it is expensive to them. A quota may
        // wait, so its steps are not held to them.
        if (adjustment.OnWhenExpensive == true && !IsInsideExpensive(from, end, facts.Periods ?? []))
        {
            problem = "A switch is turned on only inside a stretch the plan marks as expensive.";
            return null;
        }

        problem = string.Empty;
        return new DayPlanStep(adjustment.InstructionId, adjustment.EntityId, from, end, value, step.Reason, cheap, turnsOn);
    }

    // A switch is on in its steps and has no setting: one that is on when it is expensive, or one with a quota that may wait.
    static bool IsSwitch(AdjustmentFacts adjustment)
    {
        return adjustment.OnWhenExpensive == true || adjustment.Quota is not null;
    }

    static string? ValueProblem(decimal? value, AdjustmentFacts adjustment)
    {
        if (value is not { } number)
        {
            return "The value is missing.";
        }

        if (number < adjustment.MinValue || number > adjustment.MaxValue)
        {
            return $"{DayPlanText.Number(number)} °C is outside {DayPlanText.Number(adjustment.MinValue)}–{DayPlanText.Number(adjustment.MaxValue)} °C.";
        }

        return null;
    }

    // The start is the step's start as kept, so a step that is already running is judged from now.
    static bool IsInsideExpensive(DateTimeOffset start, DateTimeOffset end, List<DayPlanPeriod> periods)
    {
        return periods.Any(period =>
            period.Kind == DayPlanKinds.Expensive && period.StartUtc <= start && end <= period.EndUtc);
    }

    // A protected device is never planned, even when the AI asks. A device the home does not show is left to the other checks.
    static bool IsProtected(string entityId, Dictionary<string, HomeDevice> devices)
    {
        return devices.TryGetValue(entityId, out var device) && device.IsProtected;
    }

    static bool Overlaps(DateTimeOffset start, DateTimeOffset end, string entityId, List<DayPlanStep> kept)
    {
        return kept.Any(other => other.EntityId == entityId && start < other.EndUtc && end > other.StartUtc);
    }

    // What the AI asked for, as written, so the user can see which step was struck. A missing part shows as "?".
    static string Summary(ReadStep step)
    {
        var value = step.Value is { } number ? DayPlanText.Degrees(number) : "?";
        return $"{step.Date ?? "?"} {step.Start ?? "?"}–{step.End ?? "?"}, {value}";
    }
}

// What the step checks need: the AI's input (the active adjustments and sensors), the home's devices, the end of the last
// price slot, the home's zone and the time now. Periods are the plan's own expensive and cheap stretches, after their checks.
public sealed record StepFacts(
    DayPlanInput Input,
    Dictionary<string, HomeDevice> Devices,
    DateTimeOffset LastPriceUtc,
    TimeZoneInfo Zone,
    DateTimeOffset NowUtc,
    List<DayPlanPeriod>? Periods = null);

// The steps that were kept, in the order the AI wrote them, and the ones that were struck.
public sealed record StepResult(List<DayPlanStep> Kept, List<DayPlanStrike> Struck);
