namespace Grubbling.Agents;

// The runs that answer the chat. A message from the user starts a run of its own, with the trigger below. The run uses the
// agent's ask-first copy, so a chat run never acts on a device directly. Its summary is posted as the agent's reply.
// A paused agent still answers, and a chat run does not count against the agent's runs for the day.
public sealed class AgentChatRuns(
    AgentStore agents,
    AgentRunner runner,
    AgentQueue queue,
    AgentMessageStore messages,
    LiveRuns lives,
    AgentRunStore runs,
    AgentActionStore requests,
    TimeProvider timeProvider)
{
    // What a run that answers the chat says it was started by. The run log and the prompt show it.
    public const string Trigger = "Message from the user";

    // A run that goes on after the user approved a change in the chat. It is a chat run too.
    public const string ApprovedTrigger = "The user approved a change";

    // Shown in the chat when the run ends without an answer. The problem is added after it.
    const string CouldNotAnswer = "I could not answer: ";

    // How old a message without a reply may be and still get one after a restart.
    static readonly TimeSpan ResumeLimit = TimeSpan.FromMinutes(30);

    const string StoppedReply = "Stopped.";

    const string NothingToAdd = "I have nothing to add.";

    public static bool IsChat(string trigger)
    {
        return trigger is Trigger or ApprovedTrigger;
    }

    // Reserves the agent and queues a chat run. False when the agent is already busy: the run that is running answers
    // the message later (see QueueIfUnansweredAsync). The message must be saved before this is called.
    public bool TryQueue(string agentId, string trigger = Trigger)
    {
        if (!queue.TryReserve(agentId))
        {
            return false;
        }

        lives.Open(agentId);
        queue.Enqueue(new AgentQueueItem(agentId, trigger));
        return true;
    }

    // The agent the chat is with: Grubbling itself, which is never saved, or a saved agent. Null when there is no such agent.
    public async Task<Agent?> FindAsync(string agentId, CancellationToken ct)
    {
        return MainAgent.Is(agentId) ? MainAgent.Build() : await agents.GetAsync(agentId, ct);
    }

    // Runs the chat run and posts its reply. Null when the agent was deleted, since then nothing answers.
    public async Task<AgentRun?> RunAsync(string agentId, CancellationToken ct, string trigger = Trigger)
    {
        var live = lives.Open(agentId);
        try
        {
            return await RunAsync(agentId, trigger, live, ct);
        }
        finally
        {
            lives.Close(agentId);
        }
    }

    async Task<AgentRun?> RunAsync(string agentId, string trigger, LiveRun live, CancellationToken ct)
    {
        var agent = await FindAsync(agentId, ct);
        if (agent is null)
        {
            return null;
        }

        var run = await runner.RunAsync(agent.WithAskFirst(), trigger, false, ct, live);

        await messages.AddAsync(new AgentMessage
        {
            AgentId = agentId,
            From = AgentMessageFrom.Agent,
            Text = ReplyText(run, live),
            TimeUtc = timeProvider.GetUtcNow(),
            RunId = run.Id,
            Steps = run.Steps.Select(StepOf).ToList(),
            WorkedSeconds = (int)Math.Round((run.FinishedUtc - run.StartedUtc).TotalSeconds)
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

        if (newestFromUser is not null && newestFromUser > runStartedUtc)
        {
            TryQueue(agentId);
            return;
        }

        if (MainAgent.Is(agentId))
        {
            await ContinueAsync(runStartedUtc, ct);
        }
    }

    // Called when the user has answered a card. Grubbling goes on if a change was made since its last run. When it is
    // busy, the check after the run (QueueIfUnansweredAsync) does the same.
    public async Task ContinueAfterApprovalAsync(CancellationToken ct)
    {
        var all = await runs.ListAsync(MainAgent.Id, ct);
        await ContinueAsync(all.FirstOrDefault()?.StartedUtc ?? DateTimeOffset.MinValue, ct);
    }

    // It waits until every card of the same run is answered and done, so the user is not told about one change while deciding
    // on the next. A card from an earlier run that the user ignored does not hold it back.
    async Task ContinueAsync(DateTimeOffset lastRunUtc, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var changes = (await requests.ListAllAsync(ct)).Where(request => MainAgent.Is(request.AgentId)).ToList();
        var open = changes
            .Where(request => request.StatusAt(now) == AgentActionStatus.Pending || AgentActionStore.IsRunning(request))
            .Select(request => request.RunId)
            .ToHashSet();

        if (changes.Any(request => request.Status == AgentActionStatus.Approved && request.FinishedUtc > lastRunUtc && !open.Contains(request.RunId)))
        {
            TryQueue(MainAgent.Id, ApprovedTrigger);
        }
    }

    // Called once at the start. A message or an approval from just before the app stopped still gets its reply. An older
    // message does not: the user has moved on, and a run that stops the app must not start again for ever.
    public async Task ResumeAsync(CancellationToken ct)
    {
        var since = timeProvider.GetUtcNow() - ResumeLimit;
        var saved = await agents.ListAsync(ct);
        foreach (var agentId in saved.Select(agent => agent.Id).Prepend(MainAgent.Id))
        {
            var last = (await messages.ListAsync(agentId, ct)).LastOrDefault();
            if (last is not null && last.From == AgentMessageFrom.User && last.TimeUtc > since)
            {
                TryQueue(agentId);
            }
        }

        await ContinueAfterApprovalAsync(ct);
    }

    static AgentMessageStep StepOf(AgentStep step)
    {
        return new AgentMessageStep(step.Tool, AgentFormat.Cut(step.Arguments, LiveRun.ArgumentLimit), AgentAnswer.IsError(step.Answer));
    }

    // The summary of a run that finished, what was written before the user stopped it, or the reason a run did not answer. Cut to the length of a message.
    static string ReplyText(AgentRun run, LiveRun live)
    {
        if (run.Status == AgentRunStatus.Stopped)
        {
            var unfinished = live.UnfinishedText().Trim();
            var text = unfinished.Length == 0 ? StoppedReply : $"{unfinished}\n\n{StoppedReply}";
            return AgentFormat.Cut(text, AgentMessageRules.MaxReplyLength);
        }

        if (run.Status == AgentRunStatus.Failed)
        {
            return AgentFormat.Cut(CouldNotAnswer + run.Problem, AgentMessageRules.MaxReplyLength);
        }

        return string.IsNullOrWhiteSpace(run.Summary) ? NothingToAdd : run.Summary;
    }
}
