using Grubbling.Agents;

namespace Grubbling.Mcp;

// The agent text the MCP tools show: a short mission, and a schedule in plain words.
public static class McpAgentText
{
    // Longer missions are cut, so one agent does not fill the whole answer.
    public const int MissionLimit = 300;

    public static string Mission(string text)
    {
        return text.Length <= MissionLimit ? text : text[..MissionLimit] + "…";
    }

    // Such as "06:30 every day; 18:00 mon, tue; cron 0 7 * * *". "none" when the agent only runs when asked.
    public static string ScheduleText(Agent agent)
    {
        var parts = agent.Schedule.Select(RowText).ToList();
        if (!string.IsNullOrWhiteSpace(agent.Cron))
        {
            parts.Add($"cron {agent.Cron}");
        }

        return parts.Count == 0 ? "none" : string.Join("; ", parts);
    }

    static string RowText(AgentSchedule row)
    {
        var days = row.Days is { Count: > 0 } ? string.Join(", ", row.Days) : "every day";
        return $"{row.At} {days}";
    }
}
