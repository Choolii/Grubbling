using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Grubbling.Rules;

// The prompt text lives in Prompts/DraftInstruction.md and is compiled in as an embedded resource (see Grubbling.csproj).
public static class DraftPrompt
{
    const string ResourceName = "Grubbling.DraftInstruction.md";

    // The weekday is in the text, so the AI can reason about "tomorrow" or "on weekdays" without guessing.
    const string NowFormat = "yyyy-MM-dd HH:mm dddd";

    static readonly Lazy<string> Template = new(LoadTemplate);

    // Matches the placeholders the template has. Each one is replaced in a single pass.
    static readonly Regex Placeholder = new(@"\{\{(NOW|HOME|HISTORY)\}\}");

    public static string Build(string homeDescription, DateTimeOffset localNow, string history)
    {
        var values = new Dictionary<string, string>
        {
            ["NOW"] = localNow.ToString(NowFormat, CultureInfo.InvariantCulture),
            ["HOME"] = homeDescription,
            ["HISTORY"] = history
        };

        // One pass over the template, so text put in for one placeholder is never searched for another. The home holds
        // the user's notes, and the history holds the AI's notes and device names, so braces inside them stay as written.
        // The history sits after the home in the template, because it is the text most influenced by the user's words.
        // The model reads the prompt's own rules before it reads any of that text.
        return Placeholder.Replace(Template.Value, match => values[match.Groups[1].Value]);
    }

    static string LoadTemplate()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The drafting prompt {ResourceName} is missing from the build.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
