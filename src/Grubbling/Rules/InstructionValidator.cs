using Grubbling.HomeModel;

namespace Grubbling.Rules;

// Checks a drafted instruction against the home before the user can activate it. Pure code, no I/O.
public static class InstructionValidator
{
    // Problems block activation. Warnings only tell the user what to look at.
    public static (List<string> Problems, List<string> Warnings) Check(Instruction instruction, HomeSnapshot home)
    {
        var findings = new Findings();
        var devices = EntityChecks.IndexDevices(home);

        if (instruction.Rule is null && instruction.Goal is null && instruction.Adjustment is null && instruction.AiDecision is null)
        {
            findings.AddProblem("The instruction has no rule, goal or adjustment.");
        }

        if (instruction.Rule is not null)
        {
            RuleChecks.Check(instruction.Rule, devices, findings);
        }

        if (instruction.Goal is not null)
        {
            GoalChecks.Check(instruction.Goal, devices, findings);
        }

        if (instruction.Adjustment is not null)
        {
            AdjustmentChecks.Check(instruction.Adjustment, devices, findings);
        }

        if (instruction.AiDecision is not null)
        {
            AiDecisionChecks.Check(instruction.AiDecision, devices, findings);
        }

        return (findings.Problems, findings.Warnings);
    }

    // The last sentence of every conflict warning. Warnings stored before conflicts were kept apart carry it too,
    // so IsConflict can find and drop them.
    const string ConflictEnding = "The two may fight over it.";

    // Two adjustments of one device do not fight, because only one is carried out (see ActiveAdjustments).
    const string ReplacedEnding = "Only the one switched on last is carried out.";

    public static bool IsConflict(string warning)
    {
        return warning.EndsWith(ConflictEnding, StringComparison.Ordinal) || warning.EndsWith(ReplacedEnding, StringComparison.Ordinal);
    }

    // Warns when a ready or active instruction changes the same device as the candidate. Both would fight over it.
    public static List<string> FindConflicts(Instruction candidate, IEnumerable<Instruction> others)
    {
        var warnings = new List<string>();
        var adjusted = others.Where(other => other.Adjustment is not null).ToDictionary(other => other.Id, other => other.Adjustment!.EntityId);
        foreach (var shared in FindSameDevice(candidate, others))
        {
            var bothAdjust = candidate.Adjustment?.EntityId == shared.EntityId && adjusted.GetValueOrDefault(shared.Id) == shared.EntityId;
            var ending = bothAdjust ? ReplacedEnding : ConflictEnding;
            warnings.Add($"{shared.EntityId} is also changed by \"{shared.Name}\" ({shared.Status}). {ending}");
        }

        return warnings;
    }

    // The ready and active instructions that change a device the candidate changes too, one entry per shared device.
    // The candidate is skipped by id, so an instruction is never compared with itself.
    public static List<SameDevice> FindSameDevice(Instruction candidate, IEnumerable<Instruction> others)
    {
        var found = new List<SameDevice>();
        var ownTargets = TargetEntityIds(candidate).ToHashSet();

        foreach (var other in others)
        {
            if (other.Id == candidate.Id || !IsLive(other))
            {
                continue;
            }

            foreach (var entityId in TargetEntityIds(other).Distinct())
            {
                if (ownTargets.Contains(entityId) && MayFight(candidate, other, entityId))
                {
                    found.Add(new SameDevice(other.Id, NameOf(other), entityId, other.Status));
                }
            }
        }

        return found;
    }

    // Two instructions that only turn the device off agree on what they want, so they cannot fight over it.
    // A rule that turns it off when it is warm, and a limit that turns it off after 45 minutes, is a common pair.
    static bool MayFight(Instruction candidate, Instruction other, string entityId)
    {
        return !(OnlyTurnsOff(candidate, entityId) && OnlyTurnsOff(other, entityId));
    }

    // Users know their instructions by what they say, not by id.
    static string NameOf(Instruction instruction)
    {
        return string.IsNullOrWhiteSpace(instruction.Summary) ? instruction.Text : instruction.Summary;
    }

    // True when the instruction is a rule and every one of its actions on the device turns it off. A goal or an adjustment
    // also turns the device on or changes its setting, so it never counts.
    static bool OnlyTurnsOff(Instruction instruction, string entityId)
    {
        var actions = (instruction.Rule?.Actions ?? [])
            .Where(action => action?.EntityId == entityId)
            .ToList();

        return instruction.Goal is null
            && instruction.Adjustment is null
            && actions.Count > 0
            && actions.All(action => action!.Service?.EndsWith(".turn_off", StringComparison.Ordinal) == true);
    }

    static bool IsLive(Instruction instruction)
    {
        return instruction.Status is InstructionStatus.Ready or InstructionStatus.Active;
    }

    // The devices an instruction changes or plans. Notify actions have no entity, so they are skipped.
    public static IEnumerable<string> TargetEntityIds(Instruction instruction)
    {
        foreach (var action in instruction.Rule?.Actions ?? [])
        {
            // A null entry is reported by ActionChecks. Here it only has to be skipped, not dereferenced.
            if (action is not null && !string.IsNullOrWhiteSpace(action.EntityId))
            {
                yield return action.EntityId;
            }
        }

        if (!string.IsNullOrWhiteSpace(instruction.Adjustment?.EntityId))
        {
            yield return instruction.Adjustment.EntityId;
        }

        if (!string.IsNullOrWhiteSpace(instruction.Goal?.EntityId))
        {
            yield return instruction.Goal.EntityId;
        }
    }
}

// Another live instruction that changes one of the same devices, so the two may fight over it. The page offers to merge them.
public sealed record SameDevice(string Id, string Name, string EntityId, string Status);
