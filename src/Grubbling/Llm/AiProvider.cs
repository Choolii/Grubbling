using System.Text.Json.Serialization;

namespace Grubbling.Llm;

// One connection to an AI server: an OpenAI-compatible address and, when it needs one, a key. The models that run on
// it are kept apart (see AiModel), so the key is typed once for all of them.
// Stored in providers.json. The key stays on the server and is never returned by the API.
public sealed class AiProvider
{
    public const int DefaultTimeoutSeconds = 120;

    // Short, like an instruction id, so it is easy to read and to name in a URL.
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    // The user's own label, such as "OpenAI" or "Ollama at home".
    public string Name { get; set; } = string.Empty;

    // The address of the API, such as https://api.openai.com/v1 or http://ollama.local:11434/v1.
    public string BaseUrl { get; set; } = string.Empty;

    // Null when no key is saved. Ollama needs none.
    public string? ApiKey { get; set; }

    // Local models are slow, so this is set per provider.
    public int TimeoutSeconds { get; set; } = DefaultTimeoutSeconds;

    // Only in a providers.json written before models existed. The migration moves it to an AiModel and clears it,
    // so it is left out of every file written after that (see ProviderMigration).
    [JsonPropertyName("model")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyModel { get; set; }

    [JsonPropertyName("temperature")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? LegacyTemperature { get; set; }
}
