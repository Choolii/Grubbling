using System.Text.Json;

namespace Grubbling.Agents;

// Grubbling asks one of the other agents a question. The agent runs as it would for the user's message, with its own tools
// and scope, ask-first, and its summary is the answer. Only the main agent has this tool (see AgentToolbox.MainOnly), so
// an asked agent can never ask on. An agent that is running already is not asked: Grubbling is told to try later.
public sealed class AskAgentTool(IServiceProvider services, AgentStore agents, AgentQueue queue) : IAgentTool
{
    public const string ToolName = "ask_agent";

    // What the asked agent's run says it was started by, with the question after it.
    public const string TriggerStart = "Question from Grubbling: ";

    public const int MaxQuestionLength = 1000;

    public string Name => ToolName;

    public string Description => "Ask one of the other agents a question (see get_agents). It looks with its own tools and answers.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "agentId": { "type": "string", "description": "The id of the agent, from get_agents" },
            "question": { "type": "string", "description": "One clear question, at most 1000 characters" }
          },
          "required": ["agentId", "question"]
        }
        """);

    public static bool IsQuestion(string trigger)
    {
        return trigger.StartsWith(TriggerStart, StringComparison.Ordinal);
    }

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var agentId = AgentArguments.Text(arguments, "agentId")?.Trim() ?? string.Empty;
        var question = AgentArguments.Text(arguments, "question")?.Trim();

        if (!MainAgent.Is(context.Agent.Id) || MainAgent.Is(agentId))
        {
            return AgentAnswer.Error("Only Grubbling may ask, and it cannot ask itself.");
        }

        if (string.IsNullOrWhiteSpace(question) || question.Length > MaxQuestionLength)
        {
            return AgentAnswer.Error($"question is needed, at most {MaxQuestionLength} characters.");
        }

        var agent = await agents.GetAsync(agentId, ct);
        if (agent is null)
        {
            return AgentAnswer.Error("agentId must be the id of an agent from get_agents.");
        }

        if (!queue.TryReserve(agent.Id))
        {
            return AgentAnswer.Error($"{agent.Name} is running right now. Answer without it, or ask again later.");
        }

        AgentRun run;
        try
        {
            // Resolved here, not in the constructor: the runner holds the toolbox, which holds this tool.
            var runner = services.GetRequiredService<AgentRunner>();
            run = await runner.RunAsync(agent.WithAskFirst(), TriggerStart + question, context.TestRun, ct);
        }
        finally
        {
            queue.Release(agent.Id);
        }

        // The user may have written to the agent while it answered Grubbling. That message gets its own chat run now.
        await services.GetRequiredService<AgentChatRuns>().QueueIfUnansweredAsync(agent.Id, run.StartedUtc, ct);

        if (run.Status == AgentRunStatus.Failed)
        {
            return AgentAnswer.Error($"{agent.Name} could not answer: {run.Problem}");
        }

        return AgentAnswer.Json(new { agent = agent.Name, answer = run.Summary, runId = run.Id });
    }
}
