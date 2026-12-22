namespace Grubbling.Llm;

// What the panel sends for one provider, on add and on edit. Null means "not sent".
// For ApiKey on an edit, null keeps the saved key, "" removes it and a value replaces it.
public sealed record ProviderForm(
    string? Name,
    string? BaseUrl,
    string? ApiKey,
    int? TimeoutSeconds)
{
    // The generated ToString would print ApiKey, and a debugger or a log line would show it. Only the name and address are shown.
    public override string ToString()
    {
        return $"ProviderForm {{ Name = {Name}, BaseUrl = {BaseUrl} }}";
    }
}
