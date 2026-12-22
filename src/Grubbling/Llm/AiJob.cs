namespace Grubbling.Llm;

// The jobs that call the AI. Each one has its own model, which the user picks in the Settings tab.
public enum AiJob
{
    Draft,
    Learn,
    Review,
    Plan,
    Inventory
}
