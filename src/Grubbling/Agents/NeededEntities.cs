using System.Text.Json;
using Grubbling.Rules;

namespace Grubbling.Agents;

// Which entities the home needs, and the reason the user reads. A needed entity must stay on, so storage never offers to
// disable it. It sits with the agents because EntityDisableRules uses it, and the storage page reads it too. Pure.
public static class NeededEntities
{
    // Null when nothing needs the entity. Checked in this order: the price sensor, an instruction, then the day plan.
    public static string? ReasonFor(string entityId, NeedInputs needs)
    {
        return ReasonWith(entityId, needs, InstructionTexts(needs.Instructions));
    }

    // The reasons for many entities at once. The instructions are written out as text once, not once per entity.
    public static Dictionary<string, string> Find(IEnumerable<string> entityIds, NeedInputs needs)
    {
        var texts = InstructionTexts(needs.Instructions);
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entityId in entityIds)
        {
            var reason = ReasonWith(entityId, needs, texts);
            if (reason is not null)
            {
                found[entityId] = reason;
            }
        }

        return found;
    }

    static string? ReasonWith(string entityId, NeedInputs needs, List<InstructionText> texts)
    {
        if (entityId == needs.PriceSensor)
        {
            return "The day plan's price sensor";
        }

        foreach (var text in texts)
        {
            if (Mentions(text.Json, entityId))
            {
                return $"Used by the instruction \"{text.Instruction.Text}\"";
            }
        }

        if (needs.Watched.Contains(entityId))
        {
            return "Watched by the day plan";
        }

        return null;
    }

    // Paused instructions count too, since they may be resumed. A deleted one is no longer in the list.
    static List<InstructionText> InstructionTexts(IEnumerable<Instruction> instructions)
    {
        var texts = new List<InstructionText>();
        foreach (var instruction in instructions)
        {
            texts.Add(new InstructionText(instruction, JsonSerializer.Serialize(instruction)));
        }

        return texts;
    }

    // An entity can be a rule's target, its trigger, a condition or a reading, in many places. Searching the instruction's
    // JSON for the quoted id finds every one of them, and keeps working when a new place is added.
    static bool Mentions(string json, string entityId)
    {
        return json.Contains($"\"{entityId}\"", StringComparison.Ordinal);
    }

    sealed record InstructionText(Instruction Instruction, string Json);
}

// What NeededEntities checks: the instructions, the price sensor the day plan reads, and the entities the day plan watches.
public sealed record NeedInputs(IReadOnlyList<Instruction> Instructions, string? PriceSensor, IReadOnlyList<string> Watched);
