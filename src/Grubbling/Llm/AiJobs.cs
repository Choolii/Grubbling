namespace Grubbling.Llm;

// Which model does which job. Each id names a model in providers.json.
public sealed class AiJobs
{
    // Drafts instructions and answers follow-ups. Null only while there is no model at all.
    public string? DraftModelId { get; set; }

    // Learns price sensors, and learns them again when they change. Null means "same as drafting".
    public string? LearnModelId { get; set; }

    // Writes the daily review's note and suggestions. Null means "same as drafting".
    public string? ReviewModelId { get; set; }

    // Plans the day: when each adjustment changes, from today's and tomorrow's prices. Null means "same as drafting".
    public string? PlanModelId { get; set; }

    // Goes through the home's devices and asks about the ones it does not understand. Null means "same as drafting".
    public string? InventoryModelId { get; set; }
}
