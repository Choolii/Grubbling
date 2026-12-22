namespace Grubbling.Llm;

// The failures the provider and model settings report. Each one maps to one HTTP status in ProviderEndpoints.

// The panel sent a provider or a model that is not valid, such as a blank name. The message says what to fix. Answered with 400.
public sealed class ProviderInputException(string message) : Exception(message);

// No provider has this id. Answered with 404.
public sealed class ProviderNotFoundException(string id) : Exception($"No AI provider with id '{id}'.");

// No model has this id. Answered with 404.
public sealed class ModelNotFoundException(string id) : Exception($"No AI model with id '{id}'.");

// No model is set up for the job, so nothing can draft or learn. Answered with 503.
public sealed class NoAiProviderException() : Exception(NotSetUpMessage)
{
    public const string NotSetUpMessage = "The AI is not set up. Add a provider and a model in Grubbling's Settings tab.";
}
