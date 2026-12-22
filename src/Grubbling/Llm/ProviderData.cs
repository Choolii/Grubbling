using System.Text.Json.Serialization;

namespace Grubbling.Llm;

// The whole content of providers.json.
public sealed class ProviderData
{
    public List<AiProvider> Providers { get; set; } = [];

    public List<AiModel> Models { get; set; } = [];

    public AiJobs Jobs { get; set; } = new();

    // Only in a providers.json written before models existed. The migration moves it to Jobs and clears it.
    [JsonPropertyName("defaultId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyDefaultId { get; set; }
}
