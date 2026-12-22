namespace Grubbling.Llm;

// What one call to the AI needs: the connection of a provider and the settings of one of its models, in one flat record.
// The key is in it only so the call can send it. ToString leaves it out.
public sealed record ResolvedModel(
    string Id,
    string ProviderName,
    string BaseUrl,
    string? ApiKey,
    int TimeoutSeconds,
    string Model,
    double? Temperature,
    string? ReasoningEffort,
    string? Speed)
{
    // What the call is for, such as Plan or Agent, so the AI usage can be shown per job (see AiUses).
    public string Use { get; init; } = AiUses.Other;

    // The agent the call runs for, so the usage can be shown per agent too. Null for every other use.
    public string? AgentId { get; init; }

    public string? AgentName { get; init; }

    public static ResolvedModel Of(AiProvider provider, AiModel model)
    {
        return new ResolvedModel(
            model.Id,
            provider.Name,
            provider.BaseUrl,
            provider.ApiKey,
            provider.TimeoutSeconds,
            model.Model,
            model.Temperature,
            model.ReasoningEffort,
            model.Speed);
    }

    // The generated ToString would print ApiKey. Only the name, the address and the model are shown.
    public override string ToString()
    {
        return $"ResolvedModel {{ ProviderName = {ProviderName}, BaseUrl = {BaseUrl}, Model = {Model} }}";
    }
}
