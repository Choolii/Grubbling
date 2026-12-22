namespace Grubbling.Agents;

// One time an agent runs: a local time as HH:mm, on every day or only on the days listed (mon, tue, ...).
// Null days means every day, the same as a rule's schedule.
public sealed class AgentSchedule
{
    public string At { get; set; } = string.Empty;

    public List<string>? Days { get; set; }
}
