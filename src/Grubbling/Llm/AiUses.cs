namespace Grubbling.Llm;

// What an AI call is for, as the AI usage shows it. The jobs of AiJob keep their own names (Draft, Learn, Review, Plan,
// Inventory). Agent runs and the test button have their own, and a call that names nothing is Other.
public static class AiUses
{
    public const string Draft = nameof(AiJob.Draft);

    public const string Agent = "Agent";

    public const string Test = "Test";

    public const string Other = "Other";
}
