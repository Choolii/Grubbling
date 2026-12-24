using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Llm;

namespace Grubbling.Agents;

// Runs one agent and keeps the run. The AI looks with the agent's tools, then writes its summary. The tools only read, and
// the one write is a note on the timeline. A run never throws because the AI or Home Assistant failed: it is saved as a
// failed run, with the reason. Only the caller's own cancellation stops it.
public sealed class AgentRunner(
    ProviderStore providers,
    AgentLoop loop,
    AgentRunStore runs,
    AgentNoteStore notes,
    AgentMessageStore messages,
    AgentSuggestionStore suggestions,
    AgentActionStore requests,
    HomeClock clock,
    HomeAssistantClient homeAssistant,
    TimeProvider timeProvider,
    ILogger<AgentRunner> logger,
    AgentEvents events)
{
    // The longest summary that is kept. A longer one is cut and marked.
    public const int SummaryLimit = 2000;

    // The summary of a chat run is the reply the user reads, so it may be longer.
    public const int ChatReplyLimit = 10000;

    const string ModelGoneMessage = "The agent's model is no longer one of the AI models. Pick another one for the agent.";

    const string NoZoneMessage = "Grubbling has not read the home's time zone yet. Try again in a minute.";

    // Live is given for a chat run, so the page can follow it and the user can stop it. A stopped run is saved like any other.
    public async Task<AgentRun> RunAsync(Agent agent, string trigger, bool testRun, CancellationToken ct, LiveRun? live = null)
    {
        var runId = Guid.NewGuid().ToString("N")[..8];
        var started = timeProvider.GetUtcNow();
        var trail = new RunTrail { Live = live };

        // A look back only reads its runs and writes its notes, whatever tools and rights the agent has.
        var runAs = SelfReview.IsReview(trigger) ? SelfReview.ForReview(agent) : agent;
        var outcome = await ExecuteUntilStoppedAsync(runAs, runId, trigger, testRun, trail, ct);

        var run = new AgentRun
        {
            Id = runId,
            AgentId = agent.Id,
            AgentName = agent.Name,
            Trigger = trigger,
            TestRun = testRun,
            StartedUtc = started,
            FinishedUtc = timeProvider.GetUtcNow(),
            Status = outcome.Status,
            Problem = outcome.Problem,
            Steps = trail.Steps,
            Prompt = trail.Prompt,
            Replies = trail.Replies,
            Summary = AgentFormat.Cut(outcome.Summary, AgentChatRuns.IsChat(trigger) ? ChatReplyLimit : SummaryLimit),
            ModelId = trail.ModelId,
            ModelName = trail.ModelName,
            Usage = trail.Usage
        };

        await runs.SaveAsync(run, ct);
        PublishIfDone(agent, run, testRun);
        return run;
    }

    // Other agents may start when this one finishes a run. A test run, a chat run, an answer to Grubbling, a look back, or a
    // run that failed or was capped starts nothing.
    void PublishIfDone(Agent agent, AgentRun run, bool testRun)
    {
        if (testRun || AgentChatRuns.IsChat(run.Trigger) || AskAgentTool.IsQuestion(run.Trigger) || SelfReview.IsReview(run.Trigger) || run.Status != AgentRunStatus.Done)
        {
            return;
        }

        events.Publish(GrubblingEventKinds.AgentDone, agent.Name, agent.Id);
    }

    // Runs it, and ends it at once when the user presses Stop. A call that breaks because of the stop is a stop, not a failure.
    async Task<AgentOutcome> ExecuteUntilStoppedAsync(Agent agent, string runId, string trigger, bool testRun, RunTrail trail, CancellationToken ct)
    {
        if (trail.Live is not { } live)
        {
            return await ExecuteAsync(agent, runId, trigger, testRun, trail, ct);
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, live.StopToken);
        try
        {
            var outcome = await ExecuteAsync(agent, runId, trigger, testRun, trail, stop.Token);
            return live.StopAsked && outcome.Status == AgentRunStatus.Failed ? AgentOutcome.Stopped() : outcome;
        }
        catch (OperationCanceledException) when (live.StopAsked && !ct.IsCancellationRequested)
        {
            return AgentOutcome.Stopped();
        }
    }

    // Each step that can fail is checked here, so the run always ends with an outcome. The steps are kept in the trail.
    async Task<AgentOutcome> ExecuteAsync(Agent agent, string runId, string trigger, bool testRun, RunTrail trail, CancellationToken ct)
    {
        var model = await ResolveModelAsync(agent, ct);
        if (model is null)
        {
            return AgentOutcome.Failed(agent.ModelId is null ? NoAiProviderException.NotSetUpMessage : ModelGoneMessage);
        }

        trail.ModelId = model.Id;
        trail.ModelName = model.Model;

        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return AgentOutcome.Failed(NoZoneMessage);
        }

        try
        {
            // The rooms are read once, so the scope of every tool call of this run is checked against the same map.
            var areas = await homeAssistant.GetEntityAreasAsync(ct);
            var context = new AgentToolContext(agent, zone, runId, testRun, areas);
            var prompt = await PromptAsync(agent, trigger, zone, ct);

            var earlier = await EarlierAsync(agent, trigger, zone, ct);

            // The tools it looked up for the earlier messages are ready at once, so a follow-up need not search again.
            context.LoadedTools.UnionWith(earlier.SelectMany(message => message.ToolCalls ?? []).Select(call => call.Name));

            var limit = AgentChatRuns.IsChat(trigger) ? AgentLoop.ChatRunLimit : AgentLoop.RunLimit;

            return await loop.RunAsync(model, prompt, context, trail, earlier, limit, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return AgentOutcome.Failed("Home Assistant took too long to answer.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Agent {AgentId} could not run.", agent.Id);
            return AgentOutcome.Failed(ex.Message);
        }
    }

    // The system prompt, with the agent's notes, its suggestions, the newest messages when the run answers the chat, and
    // its own runs when it is a look back.
    async Task<string> PromptAsync(Agent agent, string trigger, TimeZoneInfo zone, CancellationToken ct)
    {
        var memory = await notes.ListAsync(agent.Id, ct);
        var conversation = await ConversationAsync(agent, trigger, ct);
        var made = await SuggestionsAsync(agent, ct);
        var reviewed = await ReviewedAsync(agent, trigger, ct);
        var changes = await ChangesAsync(agent, ct);
        var localNow = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone);

        return AgentPrompt.Build(agent, trigger, localNow, zone, memory, conversation, made, reviewed, changes);
    }

    // What the agent looked up for the messages before this one in the same conversation. Only a chat run is given it.
    async Task<List<ToolChatMessage>> EarlierAsync(Agent agent, string trigger, TimeZoneInfo zone, CancellationToken ct)
    {
        if (!AgentChatRuns.IsChat(trigger))
        {
            return [];
        }

        var start = AgentConversation.StartOf(await messages.ListAsync(agent.Id, ct));
        var inConversation = (await runs.ListAsync(agent.Id, ct)).Where(run => run.StartedUtc >= start);
        return EarlierLookups.Messages(inConversation, zone);
    }

    // The runs a look back reads. Null for every other run.
    async Task<List<AgentRun>?> ReviewedAsync(Agent agent, string trigger, CancellationToken ct)
    {
        if (!SelfReview.IsReview(trigger))
        {
            return null;
        }

        var all = await runs.ListAsync(agent.Id, ct);
        return SelfReview.RunsToReview(all);
    }

    // The changes asked for in the chat and what became of them. Only Grubbling itself asks for changes.
    async Task<List<AgentActionRequest>> ChangesAsync(Agent agent, CancellationToken ct)
    {
        if (!MainAgent.Is(agent.Id))
        {
            return [];
        }

        var all = await requests.ListAllAsync(ct);
        return all
            .Where(request => MainAgent.Is(request.AgentId))
            .OrderBy(request => request.CreatedUtc)
            .TakeLast(AgentPromptSections.ChangeLimit)
            .ToList();
    }

    // What the agent suggested and what the user did with it. Every run is told, so the agent does not repeat itself.
    async Task<List<AgentSuggestion>> SuggestionsAsync(Agent agent, CancellationToken ct)
    {
        var all = await suggestions.ListAsync(ct);
        return AgentSuggestionSelection.For(all, agent.Id, timeProvider.GetUtcNow());
    }

    // Only a chat run is shown the conversation. The newest messages come last, as the prompt says.
    async Task<List<AgentMessage>> ConversationAsync(Agent agent, string trigger, CancellationToken ct)
    {
        if (!AgentChatRuns.IsChat(trigger))
        {
            return [];
        }

        var all = await messages.ListAsync(agent.Id, ct);
        return AgentConversation.Current(all).TakeLast(AgentPromptSections.ConversationLimit).ToList();
    }

    // The agent's own model, or the drafting model when it has none. Null when that model is not set up.
    async Task<ResolvedModel?> ResolveModelAsync(Agent agent, CancellationToken ct)
    {
        var model = agent.ModelId is null
            ? await providers.GetForJobAsync(AiJob.Draft, ct)
            : await providers.ResolveAsync(agent.ModelId, ct);

        return model is null ? null : model with { Use = AiUses.Agent, AgentId = agent.Id, AgentName = agent.Name };
    }
}
