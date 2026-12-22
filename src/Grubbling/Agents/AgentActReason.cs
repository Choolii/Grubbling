namespace Grubbling.Agents;

// The reason every act tool needs: one sentence, at most 200 characters. One place, so the three act tools answer alike.
public static class AgentActReason
{
    public const int MaxLength = 200;

    // Null when the reason fits. Otherwise the error the AI reads, which says what to write.
    public static string? Problem(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return AgentAnswer.Error("reason is needed: one sentence on why you act.");
        }

        if (reason.Length > MaxLength)
        {
            return AgentAnswer.Error($"reason is at most {MaxLength} characters.");
        }

        return null;
    }
}
