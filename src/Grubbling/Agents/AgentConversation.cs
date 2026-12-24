namespace Grubbling.Agents;

// The chat with an agent is one long list of messages. A mark in it says where the user started a new conversation. The
// agent is shown only what comes after the newest mark. Nothing is deleted, so the user can still read the older messages.
public static class AgentConversation
{
    const string MarkText = "New conversation";

    public static AgentMessage Mark(string agentId, DateTimeOffset nowUtc)
    {
        return new AgentMessage
        {
            AgentId = agentId,
            From = AgentMessageFrom.Mark,
            Text = MarkText,
            TimeUtc = nowUtc
        };
    }

    // The messages after the newest mark. The messages come oldest first.
    public static List<AgentMessage> Current(List<AgentMessage> all)
    {
        var mark = all.FindLastIndex(IsMark);
        return all.Skip(mark + 1).ToList();
    }

    // When the conversation started. The earliest time there is when the user never started a new one.
    public static DateTimeOffset StartOf(List<AgentMessage> all)
    {
        return all.FindLast(IsMark)?.TimeUtc ?? DateTimeOffset.MinValue;
    }

    static bool IsMark(AgentMessage message)
    {
        return message.From == AgentMessageFrom.Mark;
    }
}
