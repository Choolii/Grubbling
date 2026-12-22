using System.Text.Json;
using Grubbling.Rules;

namespace Grubbling.Agents;

// The user's instructions that are about the scope: id, kind, status and the AI's summary. An instruction with no device in
// it, such as a note, is seen only by an agent whose scope is the whole home.
public sealed class GetInstructionsTool(InstructionStore instructions) : IAgentTool
{
    public string Name => "get_instructions";

    public string Description => "Get the instructions about the scope: kind, status and summary.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""{ "type": "object", "properties": {} }""");

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var all = await instructions.ListAsync(ct);
        var visible = all.Where(instruction => IsInScope(instruction, context));

        return AgentAnswer.Json(new
        {
            instructions = visible.Select(instruction => new
            {
                id = instruction.Id,
                kind = KindOf(instruction),
                status = instruction.Status,
                summary = instruction.Summary
            }).ToList()
        });
    }

    static bool IsInScope(Instruction instruction, AgentToolContext context)
    {
        if (context.Agent.Scope.WholeHome)
        {
            return true;
        }

        return AgentEntities.OfInstruction(instruction).Any(context.Covers);
    }

    static string KindOf(Instruction instruction)
    {
        if (instruction.Rule is not null)
        {
            return "rule";
        }

        if (instruction.Goal is not null)
        {
            return "goal";
        }

        return instruction.Adjustment is not null ? "adjustment" : "draft";
    }
}
