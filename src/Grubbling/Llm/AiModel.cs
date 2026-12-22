namespace Grubbling.Llm;

// One model that runs on a provider's connection, with the settings the user chose for it. Stored in providers.json.
public sealed class AiModel
{
    // Short, like a provider id. A model moved from an old providers.json keeps its provider's id, so old links still work.
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    public string ProviderId { get; set; } = string.Empty;

    // The name the API knows the model by, such as gpt-5-mini.
    public string Model { get; set; } = string.Empty;

    // Null means no temperature is sent. Some models refuse any value, so the default is to send nothing.
    public double? Temperature { get; set; }

    // How hard a reasoning model thinks. Null means the server's default, and nothing is sent.
    public string? ReasoningEffort { get; set; }

    // Null means standard speed. "priority" is faster and costs more, "flex" is cheaper and slower.
    // These are OpenAI's names. Other servers may refuse them, so they are only sent when the user picked one.
    public string? Speed { get; set; }

    // What a million tokens cost, sent and received, in the electricity price's currency, as the user wrote it from the
    // provider's price list. Null means unknown: Grubbling never guesses a price, so the Economy tab then shows only tokens.
    public decimal? PriceIn { get; set; }

    public decimal? PriceOut { get; set; }
}
