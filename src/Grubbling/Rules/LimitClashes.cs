using System.Globalization;

namespace Grubbling.Rules;

// A limit turns a device off after N minutes on, so a goal that runs longer on the same device is cut short. Pure: the
// caller passes in the other instructions. Like the conflicts, these are worked out when an instruction is read, and are
// not stored, so they never go stale. They are checked both ways: a new goal against the limits, and a new limit against
// the goals.
public static class LimitClashes
{
    // A goal that is not one run is split by the limit. The goal still works, so this is only a warning.
    public static List<string> Warnings(Instruction candidate, IEnumerable<Instruction> others)
    {
        var findings = new Findings();
        foreach (var clash in ClashesOf(candidate, others))
        {
            if (clash.Goal.OneRun || !clash.Exceeds)
            {
                continue;
            }

            findings.AddWarning(
                $"The limit turns this device off after {clash.Limit.Minutes} min, so a run of {Hours(clash.Goal.RunHours)} h will be split or cut short.");
        }

        return findings.Warnings;
    }

    // The last words of the problem. Problems are worked out on read, so a stored instruction can tell these apart from its
    // own problems and drop them before the new ones are added (see InstructionService).
    const string ProblemEnding = "halfway.";

    public static bool IsClashProblem(string problem)
    {
        return problem.EndsWith(ProblemEnding, StringComparison.Ordinal);
    }

    // A goal that must run in one go cannot be stopped halfway, so the limit would break it. That is a problem, which
    // blocks activation.
    public static List<string> Problems(Instruction candidate, IEnumerable<Instruction> others)
    {
        var findings = new Findings();
        foreach (var clash in ClashesOf(candidate, others))
        {
            if (!clash.Goal.OneRun || !clash.Exceeds)
            {
                continue;
            }

            findings.AddProblem($"The limit would stop the program of {clash.Limit.EntityId} halfway.");
        }

        return findings.Problems;
    }

    // Only ready and active instructions count, the same as for the conflicts. A limit and a goal on the same device make a clash.
    static IEnumerable<Clash> ClashesOf(Instruction candidate, IEnumerable<Instruction> others)
    {
        foreach (var other in others)
        {
            if (other.Id == candidate.Id || !IsLive(other))
            {
                continue;
            }

            var candidateLimit = RuleLimit.Of(candidate.Rule);
            if (candidateLimit is not null && other.Goal is { } otherGoal && otherGoal.EntityId == candidateLimit.EntityId)
            {
                yield return new Clash(candidateLimit, otherGoal);
            }

            var otherLimit = RuleLimit.Of(other.Rule);
            if (otherLimit is not null && candidate.Goal is { } ownGoal && ownGoal.EntityId == otherLimit.EntityId)
            {
                yield return new Clash(otherLimit, ownGoal);
            }
        }
    }

    static bool IsLive(Instruction instruction)
    {
        return instruction.Status is InstructionStatus.Ready or InstructionStatus.Active;
    }

    static string Hours(decimal hours)
    {
        return hours.ToString("0.##", CultureInfo.InvariantCulture);
    }

    // The run is compared in minutes, so a 2.5 hour run is longer than a 120 minute limit, and a 2 hour run is not.
    sealed record Clash(RuleLimit Limit, Goal Goal)
    {
        public bool Exceeds => Goal.RunHours * 60m > Limit.Minutes;
    }
}
