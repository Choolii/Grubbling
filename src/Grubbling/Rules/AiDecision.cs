namespace Grubbling.Rules;

// A recurring judgment made by the selected AI model. The trigger is explicit so the user knows when the model is called.
public sealed class AiDecision
{
    // A Grubbling event, currently new_prices. More event kinds can be added without changing the instruction workflow.
    public string Trigger { get; set; } = string.Empty;

    // The device the AI may change after its judgment.
    public string EntityId { get; set; } = string.Empty;

    // Exact Home Assistant services the AI may use on that device.
    public List<string> Services { get; set; } = [];

    // The task in plain language, shown to the user and supplied to the agent.
    public string Purpose { get; set; } = string.Empty;

    public string FrequencyText()
    {
        return Trigger == "new_prices"
            ? "AI is asked whenever Grubbling receives a changed electricity price curve."
            : "AI is asked when the configured event occurs.";
    }
}
