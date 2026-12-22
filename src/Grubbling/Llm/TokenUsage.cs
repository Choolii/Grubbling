namespace Grubbling.Llm;

// The tokens one call or one run used. The provider counts them, and Grubbling adds them up for an agent run.
public sealed record TokenUsage(int PromptTokens, int CompletionTokens)
{
    public TokenUsage Plus(TokenUsage other)
    {
        return new TokenUsage(PromptTokens + other.PromptTokens, CompletionTokens + other.CompletionTokens);
    }
}
