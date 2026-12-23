using Grubbling.Llm;

namespace Grubbling.Agents;

// What a run has done so far: the prompt, what the model wrote, each tool call, the tokens it used and the model's name. It is kept by the run itself, so a run
// that fails halfway still has its steps in the log.
public sealed class RunTrail
{
    public List<AgentStep> Steps { get; } = [];

    // What the chat page follows while the run goes. Null for a run that nobody watches.
    public LiveRun? Live { get; init; }

    public string? Prompt { get; set; }

    public List<AgentReply> Replies { get; } = [];

    public TokenUsage? Usage { get; private set; }

    public string? ModelId { get; set; }

    public string? ModelName { get; set; }

    // Adds one call's tokens to the run's. A call that reported none leaves the total as it was.
    public void AddUsage(TokenUsage? usage)
    {
        if (usage is null)
        {
            return;
        }

        Usage = Usage is null ? usage : Usage.Plus(usage);
    }

    // Keeps what the model wrote in one turn. A turn that only asked for tools wrote nothing, and is not kept.
    public void AddReply(string? text, int limit)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        Replies.Add(new AgentReply(AgentFormat.Cut(text, limit), Steps.Count));
    }
}
