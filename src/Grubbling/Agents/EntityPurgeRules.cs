namespace Grubbling.Agents;

// When an agent may ask to clear the history of an entity. Checked when it asks, and again when the user approves. Pure.
public static class EntityPurgeRules
{
    // The days of history a request may keep. The range stops a request from clearing a whole history by accident,
    // and from keeping one for ever.
    public const int MinKeepDays = 2;

    public const int MaxKeepDays = 365;

    // Null when the entity's history may be cleared. Otherwise the sentence the AI, or the user, reads.
    public static string? Problem(Agent agent, string entityId, string? area, int? keepDays, NeedInputs needs)
    {
        if (!agent.Tools.Contains(PurgeHistoryTool.ToolName))
        {
            return "The agent may no longer clear history.";
        }

        var daysProblem = KeepDaysProblem(keepDays);
        if (daysProblem is not null)
        {
            return daysProblem;
        }

        return EntityTargetRules.Problem(agent, entityId, area, needs);
    }

    // Null when the number of days fits. A missing number is refused too, since a purge has no default to fall back on.
    public static string? KeepDaysProblem(int? keepDays)
    {
        if (keepDays is null || keepDays < MinKeepDays || keepDays > MaxKeepDays)
        {
            return $"keepDays must be a number of days from {MinKeepDays} to {MaxKeepDays}, such as 7.";
        }

        return null;
    }
}
