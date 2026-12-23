namespace Grubbling.Executor;

// The kinds of log entry. The UI and the tests compare against these, so no caller uses a loose string.
public static class LogKinds
{
    // The service call went through.
    public const string Ran = "ran";

    // Dry run is on: Grubbling wrote down what it would have done and called nothing.
    public const string DryRun = "dry_run";

    // Grubbling chose not to act, such as an instruction that was paused or a device that is protected.
    public const string Skipped = "skipped";

    // The service call did not go through after every attempt.
    public const string Failed = "failed";

    // The user changed the device by hand, so Grubbling backed off.
    public const string Override = "override";

    // An instruction was paused.
    public const string Paused = "paused";

    // An instruction was resumed, after the user approved an agent's request to resume it.
    public const string Resumed = "resumed";

    // The planner made a new plan for a goal.
    public const string Plan = "plan";

    // The day plan was made for the adjustments. Its message is the outlook, and its blocks are the planned steps.
    public const string DayPlan = "day_plan";

    // The AI looked at the coming days. Its message is the summary, and its details are the days.
    public const string DaysAhead = "days_ahead";

    // Grubbling learned a price sensor again, because the saved recipe stopped reading its prices.
    public const string Learned = "learned";

    // Something the user should look at, which Grubbling does not act on, such as a device left on when its goal stopped.
    public const string Warning = "warning";

    // A note an agent wrote on the timeline, under the agent's name (see LogEntry.AgentName).
    public const string AgentNote = "agent_note";

    // A notification an agent sent through Home Assistant's notify services (see LogEntry.Title and LogEntry.Details).
    public const string AgentNotify = "agent_notify";

    // A change an MCP client made, such as deleting an instruction. AgentName holds the client's name.
    public const string McpChange = "mcp_change";

    // A change the user approved on a card in the chat with Grubbling.
    public const string ChatChange = "chat_change";
}
