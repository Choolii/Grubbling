namespace Grubbling.Rules;

// The adjustments that are carried out. A device follows one instruction at a time: the one switched on last, because it
// is the newest wish. A live one comes before a preview. Everything that plans or carries out adjustments asks here, so
// the AI never plans one instruction while another is carried out. Pure.
public static class ActiveAdjustments
{
    // In the order they were saved.
    public static List<Instruction> Of(List<Instruction> all)
    {
        var active = Active(all);
        return active.Where(instruction => WinnerOf(instruction, active) == instruction).ToList();
    }

    // The active adjustments that do nothing because another one has their device, each with the one that does.
    public static List<ReplacedAdjustment> Replaced(List<Instruction> all)
    {
        var active = Active(all);
        return active
            .Select(instruction => new ReplacedAdjustment(instruction, WinnerOf(instruction, active)))
            .Where(pair => pair.Instruction != pair.By)
            .ToList();
    }

    static List<Instruction> Active(List<Instruction> all)
    {
        return all
            .Where(instruction => instruction.Status == InstructionStatus.Active && instruction.Adjustment is not null)
            .ToList();
    }

    static Instruction WinnerOf(Instruction instruction, List<Instruction> active)
    {
        return active
            .Where(other => other.Adjustment!.EntityId == instruction.Adjustment!.EntityId)
            .OrderBy(other => other.PreviewOnly)
            .ThenByDescending(other => other.ActivatedUtc ?? other.UpdatedUtc)
            .First();
    }
}

public sealed record ReplacedAdjustment(Instruction Instruction, Instruction By);
