namespace Grubbling.Rules;

// The type names the drafting prompt uses. They live here so no check compares against a loose string.
public static class RuleTypes
{
    // Trigger types are time, sunrise, sunset, state and numeric. Condition types are state, numeric, time_between and any.
    public const string Time = "time";
    public const string State = "state";
    public const string Numeric = "numeric";
    public const string TimeBetween = "time_between";
    public const string Sunrise = "sunrise";
    public const string Sunset = "sunset";
    public const string Any = "any";

    // The triggers that come once a day at a known time. Only these can be limited to some days.
    public static bool IsDaily(string type)
    {
        return type is Time or Sunrise or Sunset;
    }

    // The answers the drafting prompt can give.
    public const string RuleKind = "rule";
    public const string GoalKind = "goal";
    public const string AdjustmentKind = "adjustment";
    public const string AiDecisionKind = "ai_decision";
    public const string QuestionsKind = "questions";
}
