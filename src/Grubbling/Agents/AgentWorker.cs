using Microsoft.Extensions.Logging;
using Grubbling.Executor;
using Grubbling.Settings;

namespace Grubbling.Agents;

// Runs the agents that were queued, in the background. The scheduled and event runs go one at a time, and the chat runs go
// one at a time beside them. A run may take minutes, so it never runs on the planner pass. Like the planner, it does nothing when the background loops are turned off (ExecutorEnabled),
// and the tests run an agent by calling the runner directly.
public sealed class AgentWorker(
    IServiceScopeFactory scopes,
    AgentQueue queue,
    AgentActionStore requests,
    GrubblingSettings settings,
    ILogger<AgentWorker> logger) : BackgroundService
{
    const string Interrupted = "Grubbling was restarted before this was done. Look whether it was done before you try again.";

    // The page is not served until this is done, so a change that is approved from now on is never closed by mistake.
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        if (settings.ExecutorEnabled)
        {
            await SafeRun.RunAsync(() => requests.CloseInterruptedAsync(Interrupted, cancellationToken), logger, LogLevel.Error, cancellationToken,
                "Could not close the changes that were cut off by the restart.");
        }

        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.ExecutorEnabled)
        {
            return;
        }

        await SafeRun.RunAsync(() => ResumeChatsAsync(stoppingToken), logger, LogLevel.Error, stoppingToken,
            "Could not go on with the chats after the restart.");

        await Task.WhenAll(
            WorkAsync(queue.NextAsync, stoppingToken),
            WorkAsync(queue.NextChatAsync, stoppingToken));
    }

    async Task ResumeChatsAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AgentChatRuns>().ResumeAsync(ct);
    }

    // Takes one run after another from one of the queue's two lines, until the app stops.
    async Task WorkAsync(Func<CancellationToken, ValueTask<AgentQueueItem>> nextAsync, CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                var item = await nextAsync(stoppingToken);
                await SafeRun.RunAsync(() => RunOneAsync(item, stoppingToken), logger, LogLevel.Error, stoppingToken,
                    "The agent run for agent {AgentId} failed.", item.AgentId);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping the host is not an error.
        }
    }

    // Runs one queued item and releases the agent, even when the run fails. A run that ended may leave a message of the
    // user unanswered, since the user wrote while it ran; then a chat run is queued for it, after the agent is free.
    internal async Task RunOneAsync(AgentQueueItem item, CancellationToken ct)
    {
        AgentRun? run;
        try
        {
            run = await RunItemAsync(item, ct);
        }
        finally
        {
            queue.Release(item.AgentId);
        }

        if (run is not null)
        {
            await QueueUnansweredAsync(item.AgentId, run.StartedUtc, ct);
        }
    }

    // A chat run answers at once, even for a paused agent. A scheduled or event run is skipped when the agent was deleted
    // or paused while it waited.
    async Task<AgentRun?> RunItemAsync(AgentQueueItem item, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;

        if (AgentChatRuns.IsChat(item.Trigger))
        {
            return await services.GetRequiredService<AgentChatRuns>().RunAsync(item.AgentId, ct, item.Trigger);
        }

        var agent = await services.GetRequiredService<AgentStore>().GetAsync(item.AgentId, ct);
        if (agent is null || agent.Status != AgentStatus.Active)
        {
            return null;
        }

        return await services.GetRequiredService<AgentRunner>().RunAsync(agent, item.Trigger, false, ct);
    }

    async Task QueueUnansweredAsync(string agentId, DateTimeOffset runStartedUtc, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AgentChatRuns>().QueueIfUnansweredAsync(agentId, runStartedUtc, ct);
    }
}
