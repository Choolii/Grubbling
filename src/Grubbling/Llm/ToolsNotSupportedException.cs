namespace Grubbling.Llm;

// The model refused the tools in the request. Most models that cannot call tools do this, and the agent needs another model.
// The server's own words are kept in the message, because a refusal can also be about one setting of the model, not the tools.
public sealed class ToolsNotSupportedException(string serverSaid) : Exception($"{NotSupportedMessage} The AI server said: {serverSaid}")
{
    public const string NotSupportedMessage = "This model cannot call tools. Pick another model for the agent.";
}
