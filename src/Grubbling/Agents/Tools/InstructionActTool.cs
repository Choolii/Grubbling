using System.Text.Json;
using Grubbling.Rules;

namespace Grubbling.Agents;

// The pause and resume tools. They always ask the user first, and the approval calls InstructionService (see AgentActionApprover).
// An instruction the agent may not touch is refused, as is one that does not exist.
public abstract class InstructionActTool(AgentStore agents, InstructionStore instructions, AgentActionAsker asker, AgentActLimits limits) : IAgentTool
{
    public abstract string Name { get; }

    public abstract string Description { get; }

    // The request's service, which says whether it is a pause or a resume (see AgentActionServices).
    protected abstract string Service { get; }

    public string Level => AgentToolLevels.Act;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "instructionId": { "type": "string", "description": "The id of the instruction, from the ones you may pause or resume" },
            "reason": { "type": "string", "description": "Why, in one English sentence, at most 200 characters" }
          },
          "required": ["instructionId", "reason"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var instructionId = AgentArguments.Text(arguments, "instructionId")?.Trim();
        if (string.IsNullOrWhiteSpace(instructionId))
        {
            return AgentAnswer.Error("instructionId is needed: the id of the instruction, from the list you may pause or resume.");
        }

        // The agent is read again, so a list the user changed during the run counts at once.
        var agent = await agents.GetAsync(context.Agent.Id, ct);
        if (agent is null || agent.Status != AgentStatus.Active)
        {
            return AgentAnswer.Error("The agent is not active any more, so it may not act.");
        }

        if (!agent.Instructions.Contains(instructionId))
        {
            return AgentAnswer.Error($"The agent may not pause or resume instruction '{instructionId}'.");
        }

        if (await instructions.GetAsync(instructionId, ct) is null)
        {
            return AgentAnswer.Error($"No instruction with id '{instructionId}'.");
        }

        var reason = AgentArguments.Text(arguments, "reason")?.Trim() ?? string.Empty;
        if (AgentActReason.Problem(reason) is { } reasonProblem)
        {
            return reasonProblem;
        }

        if (await limits.ProblemAsync(context, ct) is { } capProblem)
        {
            return AgentAnswer.Error(capProblem);
        }

        context.CountAction();
        if (context.TestRun)
        {
            return AgentAnswer.Json(new { ok = true, testRun = true, wouldDo = "ask first" });
        }

        var request = new AgentActionRequest
        {
            InstructionId = instructionId,
            Service = Service,
            Reason = reason
        };

        return await asker.AskAsync(agent, context, request, ct);
    }
}

// Asks the user to pause one of the instructions the agent may pause. Nothing is paused until the user approves.
public sealed class PauseInstructionTool(AgentStore agents, InstructionStore instructions, AgentActionAsker asker, AgentActLimits limits)
    : InstructionActTool(agents, instructions, asker, limits)
{
    public const string ToolName = "pause_instruction";

    public override string Name => ToolName;

    public override string Description => "Ask the user to pause one of the instructions you may pause. The user approves with one click.";

    protected override string Service => AgentActionServices.PauseInstruction;
}

// Asks the user to resume one of the instructions the agent may resume. Nothing is resumed until the user approves.
public sealed class ResumeInstructionTool(AgentStore agents, InstructionStore instructions, AgentActionAsker asker, AgentActLimits limits)
    : InstructionActTool(agents, instructions, asker, limits)
{
    public const string ToolName = "resume_instruction";

    public override string Name => ToolName;

    public override string Description => "Ask the user to resume one of the instructions you may resume. The user approves with one click.";

    protected override string Service => AgentActionServices.ResumeInstruction;
}
