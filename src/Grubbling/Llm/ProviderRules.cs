namespace Grubbling.Llm;

// The checks a provider must pass before it is saved. Each message names the field, so the panel can say what to fix.
// A model has its own checks (see ModelRules).
public static class ProviderRules
{
    public const int MinTimeoutSeconds = 5;

    // Ten minutes is already far longer than any answer should take.
    public const int MaxTimeoutSeconds = 600;

    public static void RequireValid(ProviderForm form)
    {
        RequireText(form.Name, "Name is empty. Give the provider a name, such as \"OpenAI\".");
        RequireAddress(form.BaseUrl);
        RequireTimeout(form.TimeoutSeconds);
    }

    static void RequireText(string? value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ProviderInputException(message);
        }
    }

    static void RequireAddress(string? value)
    {
        if (IsHttpUrl(value))
        {
            return;
        }

        throw new ProviderInputException("Address must be a full web address that starts with http:// or https://, such as https://api.openai.com/v1.");
    }

    // Null means the default. The default is applied when the provider is made, so only a sent value is checked.
    static void RequireTimeout(int? value)
    {
        if (value is < MinTimeoutSeconds or > MaxTimeoutSeconds)
        {
            throw new ProviderInputException($"Timeout must be between {MinTimeoutSeconds} and {MaxTimeoutSeconds} seconds.");
        }
    }

    static bool IsHttpUrl(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
    }
}
