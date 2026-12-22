namespace Grubbling.Agents;

// The runs that answer the chat. A message from the user starts a run of its own, with the trigger below. The run uses the
// agent's ask-first copy, so a chat run never acts on a device directly. Its summary is posted as the agent's reply.
// A paused agent still answers, and a chat run does not count against the agent's runs for the day.
public sealed class AgentChatRuns(
    AgentStore agents,
    AgentRunner runner,
    AgentQueue queue,
    AgentMessageStore messages,
    TimeProvider timeProvider)
{
    // What a run that answers the chat says it was started by. The run log and the prompt show it.
    public const string Trigger = "Message from the user";

    // Shown in the chat when the run ends without an answer. The problem is added after it.
    const string CouldNotAnswer = "I could not answer: ";

    const string NothingToAdd = "I have nothing to add.";

    public static bool IsChat(string trigger)
    {
        return trigger == Trigger;
    }

    // Reserves the agent and queues a chat run. False when the agent is already busy: the run that is running answers
    // the message later (see QueueIfUnansweredAsync). The message must be saved before this is called.
    public bool TryQueue(string agentId)
    {
        if (!queue.TryReserve(agentId))
        {
            return false;
        }

        queue.Enqueue(new AgentQueueItem(agentId, Trigger));
        return true;
    }

    // The agent the chat is with: Grubbling itself, which is never saved, or a saved agent. Null when there is no such agent.
    public async Task<Agent?> FindAsync(string agentId, CancellationToken ct)
    {
        return MainAgent.Is(agentId) ? MainAgent.Build() : await agents.GetAsync(agentId, ct);
    }

    // Runs the chat run and posts its reply. Null when the agent was deleted, since then nothing answers.
    public async Task<AgentRun?> RunAsync(string agentId, CancellationToken ct)
    {
        var agent = await FindAsync(agentId, ct);
        if (agent is null)
        {
            return null;
        }

        var run = await runner.RunAsync(agent.WithAskFirst(), Trigger, false, ct);

        await messages.AddAsync(new AgentMessage
        {
            AgentId = agentId,
            From = AgentMessageFrom.Agent,
            Text = ReplyText(run),
            TimeUtc = timeProvider.GetUtcNow(),
            RunId = run.Id
        }, ct);

        return run;
    }

    // Called once a run has ended and the agent is free. If the user wrote while that run was going, a chat run is queued
    // for the message. The check comes after the release, so a message that arrives now either queues here or queues itself.
    public async Task QueueIfUnansweredAsync(string agentId, DateTimeOffset runStartedUtc, CancellationToken ct)
    {
        var all = await messages.ListAsync(agentId, ct);
        var newestFromUser = all
            .Where(message => message.From == AgentMessageFrom.User)
            .Select(message => (DateTimeOffset?)message.TimeUtc)
            .Max();

        if (newestFromUser is null || newestFromUser <= runStartedUtc)
        {
            return;
        }

        TryQueue(agentId);
    }

    // The summary of a run that finished, or the reason a run did not answer. Cut to the length of a message.
    static string ReplyText(AgentRun run)
    {
        if (run.Status == AgentRunStatus.Failed)
        {
            return AgentFormat.Cut(CouldNotAnswer + run.Problem, AgentMessageRules.MaxLength);
        }

        return string.IsNullOrWhiteSpace(run.Summary) ? NothingToAdd : run.Summary;
    }
}
