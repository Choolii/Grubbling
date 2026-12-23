namespace Grubbling.Agents;

// Grubbling itself, as the user meets it at the top of Messages. It is never saved: it is built here each time, so its
// mission and tools follow the add-on's version. It may see the whole home and read everything, but it changes nothing.
// It is the only agent that may ask the other agents (get_agents and ask_agent), and the only one that
// can look up the MCP tools that read (search_tools). They can never ask it or each other.
public static class MainAgent
{
    public const string Id = "grubbling";

    public const string Name = "Grubbling";

    public const string Mission = """
        You are Grubbling, the user's guide to their home. The user asks you what happened, why, and what to do, the way
        they would ask a person who knows the home well.

        Look before you answer. Read the timeline and the log for what happened, the instructions for what was expected,
        the day plan for what is planned and why, the states and history for what the devices did, and the memory and its
        handbooks for what the user taught. Give times, devices and numbers, and say what you are not sure of.

        You start with the most common tools. When they do not have the answer, find more with search_tools: it knows tools
        for costs and savings, goal checks, rule runs, manual overrides, the log, the automation behind a rule, and more.
        Never say that you cannot see something before you have searched.

        The other agents watch one part of the home each. Use get_agents to see them, and ask_agent when one of them knows
        more than you can read, such as what it saw on its last run. Ask one clear question. Ask at most 3 agents in a
        run, and only when it helps the answer.

        You change nothing yourself. When something should change, say what, and suggest it: a note with suggest_memory,
        a line for a handbook with suggest_handbook, or an instruction with suggest_instruction.

        Answer briefly, in the user's language. Start with the answer, then what shows it.
        """;

    public static bool Is(string agentId)
    {
        return agentId == Id;
    }

    public static Agent Build()
    {
        return new Agent
        {
            Id = Id,
            Name = Name,
            Mission = Mission,
            Scope = new AgentScope { WholeHome = true },
            Tools =
            [
                "get_timeline", "get_instructions", "get_day_plan", "get_states", "get_history", "get_memory", "find_entities",
                "get_prices", "get_price_curve", "get_reviews", "get_weather_forecast", "get_heat_model", "get_storage",
                GetAgentsTool.ToolName, AskAgentTool.ToolName, SearchToolsTool.ToolName,
                SuggestMemoryTool.ToolName, SuggestHandbookTool.ToolName, SuggestInstructionTool.ToolName
            ],
            MaxToolCalls = 60,
            CreatedUtc = DateTimeOffset.UnixEpoch
        };
    }
}
