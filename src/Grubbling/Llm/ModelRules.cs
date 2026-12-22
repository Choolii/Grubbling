namespace Grubbling.Llm;

// The checks a model must pass before it is saved. Each message names the field, so the panel can say what to fix.
// The lists are the values the panel offers. Null or blank means the default, which is always allowed.
public static class ModelRules
{
    public static readonly string[] ReasoningEfforts = ["minimal", "low", "medium", "high"];

    public static readonly string[] Speeds = ["priority", "flex"];

    public static void RequireValid(ModelForm form)
    {
        RequireModelName(form.Model);
        RequireTemperature(form.Temperature);
        RequireOneOf(form.ReasoningEffort, ReasoningEfforts, "Reasoning level must be minimal, low, medium or high. Leave it at Default for a model that does not reason.");
        RequireOneOf(form.Speed, Speeds, "Speed must be priority or flex. Leave it at Standard for the normal speed.");
        RequirePrice(form.PriceIn, "Price in");
        RequirePrice(form.PriceOut, "Price out");
    }

    static void RequirePrice(decimal? value, string field)
    {
        if (value < 0)
        {
            throw new ProviderInputException($"{field} cannot be below zero. Leave it empty when the price is not known.");
        }
    }

    static void RequireModelName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ProviderInputException("Model is empty. Write the model name, such as gpt-5-mini.");
        }
    }

    // Some models refuse any temperature, so it is optional. A value outside 0 to 2 is refused by most APIs anyway.
    static void RequireTemperature(double? value)
    {
        if (value is < 0 or > 2)
        {
            throw new ProviderInputException("Temperature must be between 0 and 2. Leave it empty to send none.");
        }
    }

    static void RequireOneOf(string? value, string[] allowed, string message)
    {
        if (string.IsNullOrWhiteSpace(value) || allowed.Contains(value))
        {
            return;
        }

        throw new ProviderInputException(message);
    }
}
