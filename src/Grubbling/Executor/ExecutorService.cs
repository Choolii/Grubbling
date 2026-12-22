using System.Threading.Channels;
using Grubbling.Agents;
using Grubbling.Automations;
using Grubbling.Checks;
using Grubbling.Expectations;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Settings;
using Grubbling.Switches;

namespace Grubbling.Executor;

// Runs the executor in the background. A listener puts state changes and rule runs on queues, drain loops work through
// the queues, a tick checks the planned actions and the rule runs, and the automation check keeps Home Assistant in line
// with the rules. Each unit of work gets its own DI scope, so this singleton never captures a transient service.
public sealed class ExecutorService(
    IServiceScopeFactory scopes,
    HomeAssistantEvents events,
    SocketHealth socket,
    StateCache states,
    PlanQueue plan,
    TimeProvider timeProvider,
    GrubblingSettings settings,
    AutomationContexts contexts,
    ILogger<ExecutorService> logger) : BackgroundService
{
    public const int ChangeCapacity = 1000;

    // Planned actions are checked this often. A planned action can run up to this late.
    public static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(15);

    // The rules' automations are compared with Home Assistant this often, and once when the app starts.
    public static readonly TimeSpan AutomationCheckInterval = TimeSpan.FromMinutes(5);

    // Waits between reconnects. The last one is the cap, so a dead Home Assistant is retried once a minute.
    static readonly TimeSpan[] Backoff = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)];

    // How often the missing-URL state is checked again. The URL is usually set by the user in one go.
    static readonly TimeSpan MissingUrlCheckInterval = TimeSpan.FromMinutes(1);

    // A loop that failed is started again after this pause, so a crash loop does not spin the CPU.
    static readonly TimeSpan RestartDelay = TimeSpan.FromSeconds(5);

    // Home Assistant drops websocket clients that fall behind. So the listener never waits for a slow rule: it only
    // queues the change. When the queue is full the oldest change is dropped, and a warning says so.
    readonly Channel<StateChange> changes = Channel.CreateBounded<StateChange>(new BoundedChannelOptions(ChangeCapacity)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
        SingleWriter = true
    });

    // Rule runs are queued the same way, so the listener is never held up while a run is recorded.
    readonly Channel<AutomationFired> firings = Channel.CreateBounded<AutomationFired>(new BoundedChannelOptions(ChangeCapacity)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
        SingleWriter = true
    });

    // The queue, for tests. Production code reads it only through the drain loop.
    internal ChannelReader<StateChange> Queue => changes.Reader;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.ExecutorEnabled)
        {
            logger.LogInformation("The executor is turned off by Grubbling:ExecutorEnabled, so no rules or planned actions will run.");
            return;
        }

        try
        {
            await Task.WhenAll(
                KeepRunningAsync("events", EventsLoopAsync, stoppingToken),
                KeepRunningAsync("changes", DrainChangesAsync, stoppingToken),
                KeepRunningAsync("firings", DrainFiringsAsync, stoppingToken),
                KeepRunningAsync("ticks", TickLoopAsync, stoppingToken),
                KeepRunningAsync("automations", AutomationLoopAsync, stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping the host is not an error.
        }
    }

    // Applies one state change: the cache first, then a possible manual override. The rules themselves are Home Assistant's.
    internal async Task HandleChangeAsync(StateChange change, CancellationToken ct = default)
    {
        // The cache is updated first, so a check that reads a state sees the new value.
        states.Apply(change);

        // The switch is recorded on its own, so a failure there never stops the check for a manual change, and the other way round.
        await SafeRun.RunAsync(() => RecordSwitchAsync(change, ct), logger, LogLevel.Error, ct,
            "Could not record the on or off change of {EntityId}.", change.EntityId);

        // The agents that wait for a device. Its own step too, so a failed check never stops the manual change check.
        await SafeRun.RunAsync(() => WatchAgentsForChangeAsync(change, ct), logger, LogLevel.Error, ct,
            "Could not check the agent events of {EntityId}.", change.EntityId);

        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ManualChangeHandler>().HandleAsync(change, ct);
    }

    async Task RecordSwitchAsync(StateChange change, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DeviceSwitchRecorder>().HandleAsync(change, ct);
    }

    async Task WatchAgentsForChangeAsync(StateChange change, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AgentEventWatcher>().OnStateChangeAsync(change, ct);
    }

    // Records one rule run that Home Assistant reported, and offers the same run to the agents. Each step has its own error
    // handling, so a run that cannot be recorded still reaches the agents, and the other way round. Every automation counts,
    // including those Grubbling did not write.
    internal async Task HandleFiringAsync(AutomationFired fired, CancellationToken ct = default)
    {
        // The separate preview event reports the outcome after Home Assistant evaluates the rule's conditions.
        if (fired.Name.StartsWith(AutomationBuilder.PreviewAliasPrefix, StringComparison.Ordinal)
            && AutomationBuilder.InstructionIdOf(fired.AutomationId) is not null)
        {
            return;
        }

        await SafeRun.RunAsync(() => RecordRuleRunAsync(fired, ct), logger, LogLevel.Error, ct,
            "Could not record the run of automation {AutomationId}.", fired.AutomationId);

        if (fired.IsPreview)
        {
            return;
        }

        await SafeRun.RunAsync(() => WatchAgentsForFiringAsync(fired, ct), logger, LogLevel.Error, ct,
            "Could not check the agent events of automation {AutomationId}.", fired.AutomationId);
    }

    async Task RecordRuleRunAsync(AutomationFired fired, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RuleRunWatcher>().OnFiredAsync(fired, ct);
    }

    async Task WatchAgentsForFiringAsync(AutomationFired fired, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AgentEventWatcher>().OnAutomationFiredAsync(fired, ct);
    }

    // One tick: the rule runs whose 30 seconds have passed, the time rules that did not run, then the planned actions
    // that are due. The rule checks come first, and each has its own error handling, so a failed check never holds up
    // a planned action.
    internal async Task RunTickAsync(DateTime fromLocal, DateTime toLocal, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var watcher = services.GetRequiredService<RuleRunWatcher>();
        var missed = services.GetRequiredService<RuleMissedChecker>();
        var nowUtc = timeProvider.GetUtcNow();

        await SafeRun.RunAsync(() => watcher.CheckFollowThroughAsync(nowUtc, ct), logger, LogLevel.Error, ct,
            "The follow-through check of the rules failed for this tick.");
        await SafeRun.RunAsync(() => missed.CheckAsync(fromLocal, toLocal, ct), logger, LogLevel.Error, ct,
            "The missed-run check of the rules failed for this tick.");
        await SafeRun.RunAsync(() => services.GetRequiredService<StateFollowThrough>().CheckAsync(nowUtc, ct), logger, LogLevel.Error, ct,
            "The state check of Grubbling's own calls failed for this tick.");
        await SafeRun.RunAsync(() => services.GetRequiredService<EffectCheck>().CheckAsync(nowUtc, ct), logger, LogLevel.Error, ct,
            "The effect check of the runs and raises failed for this tick.");

        var due = await plan.TakeDueAsync(nowUtc, ct);
        await services.GetRequiredService<PlannedActionRunner>().RunDueAsync(due, nowUtc, ct);
    }

    // Queues one change for the drain loop. It never waits, so the listener keeps reading the socket.
    internal void Enqueue(StateChange change)
    {
        if (changes.Reader.Count >= ChangeCapacity)
        {
            logger.LogWarning("The state change queue is full, so the oldest change was dropped. A rule may have missed it.");
        }

        changes.Writer.TryWrite(change);
    }

    // Queues one rule run for the drain loop, the same way as a state change.
    internal void EnqueueFiring(AutomationFired fired)
    {
        if (firings.Reader.Count >= ChangeCapacity)
        {
            logger.LogWarning("The rule run queue is full, so the oldest run was dropped. A run may not be recorded.");
        }

        firings.Writer.TryWrite(fired);
    }

    Task EnqueueAsync(StateChange change)
    {
        Enqueue(change);
        return Task.CompletedTask;
    }

    Task EnqueueFiringAsync(AutomationFired fired)
    {
        EnqueueFiring(fired);
        return Task.CompletedTask;
    }

    // The automation's context is remembered here, while the event is read. The state changes of its actions come after
    // it on the socket, and they are handled on another loop, so a later look could miss the run.
    Task RememberFiringAsync(AutomationFired fired)
    {
        contexts.Remember(fired);
        return EnqueueFiringAsync(fired);
    }

    // Backoff for reconnect attempt number failures (0 is the first retry).
    internal static TimeSpan BackoffFor(int failures)
    {
        return Backoff[Math.Min(failures, Backoff.Length - 1)];
    }

    // Each loop is isolated. A loop that fails is logged and started again after a pause, and the others keep running.
    // A loop that returns normally, which happens only when stopping, ends here.
    async Task KeepRunningAsync(string name, Func<CancellationToken, Task> loop, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var error = await SafeRun.RunAsync(() => loop(ct), logger, LogLevel.Error, ct,
                "The {Loop} loop stopped with an error. It starts again in 5 s.", name);
            if (error is null)
            {
                return;
            }

            await Task.Delay(RestartDelay, timeProvider, ct);
        }
    }

    async Task EventsLoopAsync(CancellationToken ct)
    {
        var failures = 0;
        var warnedNoUrl = false;

        while (!ct.IsCancellationRequested)
        {
            if (string.IsNullOrWhiteSpace(settings.HomeAssistantUrl))
            {
                if (!warnedNoUrl)
                {
                    logger.LogWarning("Home Assistant URL is not set, so the executor is waiting. Set Grubbling:HomeAssistantUrl.");
                    warnedNoUrl = true;
                }

                await Task.Delay(MissingUrlCheckInterval, timeProvider, ct);
                continue;
            }

            warnedNoUrl = false;
            var connectedAt = timeProvider.GetUtcNow();

            await SafeRun.RunAsync(
                () => events.ListenAsync(
                    () => OnSubscribedAsync(ct),
                    change => EnqueueAsync(change),
                    fired => RememberFiringAsync(fired),
                    ct),
                logger,
                LogLevel.Warning,
                ct,
                "The Home Assistant event connection failed.");

            // Events are lost from here until the next connection, so the missed-run check must not judge that time.
            socket.MarkDown();

            // A connection that lasted at least the longest wait was healthy, so the next failure starts from the shortest.
            if (timeProvider.GetUtcNow() - connectedAt >= Backoff[^1])
            {
                failures = 0;
            }

            var delay = BackoffFor(failures);
            failures++;

            logger.LogWarning("The Home Assistant event connection stopped. Reconnecting in {Seconds} s.", delay.TotalSeconds);
            await Task.Delay(delay, timeProvider, ct);
        }
    }

    // The subscriptions are confirmed, so the socket counts as up from now. Then every state is read again, so a change
    // missed while disconnected is recovered.
    async Task OnSubscribedAsync(CancellationToken ct)
    {
        socket.MarkUp(timeProvider.GetUtcNow());
        await ReloadStatesAsync(ct);
    }

    // Reads every state again. Changes missed while disconnected are recovered this way.
    async Task ReloadStatesAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var homeAssistant = scope.ServiceProvider.GetRequiredService<HomeAssistantClient>();

        var latest = await homeAssistant.GetStatesAsync(ct);
        states.Load(latest);
    }

    // Works through the queue in order. A change that fails is logged, and the next change still runs.
    async Task DrainChangesAsync(CancellationToken ct)
    {
        await foreach (var change in changes.Reader.ReadAllAsync(ct))
        {
            await SafeRun.RunAsync(() => HandleChangeAsync(change, ct), logger, LogLevel.Error, ct,
                "Could not handle the state change of {EntityId}.", change.EntityId);
        }
    }

    // The same as DrainChangesAsync, for rule runs. A run that cannot be recorded is logged, and the next one still runs.
    async Task DrainFiringsAsync(CancellationToken ct)
    {
        await foreach (var fired in firings.Reader.ReadAllAsync(ct))
        {
            await SafeRun.RunAsync(() => HandleFiringAsync(fired, ct), logger, LogLevel.Error, ct,
                "Could not record the run of automation {AutomationId}.", fired.AutomationId);
        }
    }

    async Task TickLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TickInterval, timeProvider);
        var window = new TickWindow();

        while (await timer.WaitForNextTickAsync(ct))
        {
            var span = window.Advance(await TryLocalNowAsync(ct));
            if (span is null)
            {
                // No zone has been read yet, so there is no trustworthy time. Nothing is checked and nothing is skipped over.
                continue;
            }

            var (from, to) = span.Value;
            await SafeRun.RunAsync(() => RunTickAsync(from, to, ct), logger, LogLevel.Error, ct,
                "The rule and plan check failed for this tick.");
        }
    }

    // The rules' automations are checked on start and then every five minutes. One failed check is logged, and the next
    // check still runs on time.
    async Task AutomationLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(AutomationCheckInterval, timeProvider);
        do
        {
            await SafeRun.RunAsync(() => CheckAutomationsAsync(ct), logger, LogLevel.Error, ct,
                "The automation check failed. It runs again in five minutes.");
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    async Task CheckAutomationsAsync(CancellationToken ct)
    {
        // Without a Home Assistant address there is nothing to compare with, so the check waits for the next round.
        if (string.IsNullOrWhiteSpace(settings.HomeAssistantUrl))
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;

        // The protection check runs first, so an instruction of a protected device is paused before the sync could write it again.
        await SafeRun.RunAsync(() => services.GetRequiredService<ProtectionPauses>().PauseProtectedAsync(ct), logger, LogLevel.Error, ct,
            "The protection check of the rules failed. It runs again in five minutes.");
        await services.GetRequiredService<AutomationSync>().CheckAllAsync(ct);
    }

    // Null until the home's zone has been read once. The tick must not guess the time.
    async Task<DateTime?> TryLocalNowAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var local = await scope.ServiceProvider.GetRequiredService<HomeClock>().TryLocalNowAsync(ct);
        return local?.DateTime;
    }
}
