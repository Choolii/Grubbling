namespace Grubbling.Llm;

// What the panel sends for one model, on add and on edit. Each field replaces the saved one, so null clears it:
// no temperature, the server's default reasoning level, the standard speed and no prices.
// PriceIn and PriceOut are per million tokens (see AiModel).
public sealed record ModelForm(
    string? Model,
    double? Temperature,
    string? ReasoningEffort,
    string? Speed,
    decimal? PriceIn = null,
    decimal? PriceOut = null);
