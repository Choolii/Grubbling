using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Planner;
using Grubbling.Settings;

namespace Grubbling.Attention;

// Sends the problems on the "Needs attention" card to the notify service the user named in the add-on options. Several
// problems go in one message, and at most one message is sent in each Gap, so a bad hour does not flood a phone. Nothing is
// sent in a dry run. Transient: it holds the typed HttpClient.
public sealed class ProblemNotifier(
    ActionLog log,
    AttentionStore store,
    HomeAssistantClient homeAssistant,
    GrubblingSettings settings,
    TimeProvider timeProvider,
    ILogger<ProblemNotifier> logger)
{
    public static readonly TimeSpan Gap = TimeSpan.FromMinutes(15);

    // A problem older than this is no news, such as one from a long dry run.
    static readonly TimeSpan OldestTold = TimeSpan.FromHours(24);

    // More than this is hard to read on a phone. The rest are on the Home tab.
    const int MaxShown = 3;

    const int LogRead = 500;

    const string Title = "Grubbling needs attention";

    public async Task RunAsync(CancellationToken ct)
    {
        if (settings.DryRun || settings.ProblemNotifyService is not { } service)
        {
            return;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var data = await store.LoadAsync(ct);
        if (data.NotifiedUtc is not { } toldUtc)
        {
            // The first look only sets the start, so a user who turns this on does not hear about old problems.
            await store.ChangeAsync(saved => saved.NotifiedUtc = nowUtc, ct);
            return;
        }

        if (data.NotifyTriedUtc is { } triedUtc && nowUtc < triedUtc + Gap)
        {
            return;
        }

        var problems = await ProblemsAsync(Times.Later(toldUtc, nowUtc - OldestTold), ct);
        if (problems.Count > 0)
        {
            await TellAsync(service, problems, nowUtc, ct);
        }
    }

    // Newest first, as the log lists them.
    async Task<List<LogEntry>> ProblemsAsync(DateTimeOffset afterUtc, CancellationToken ct)
    {
        var entries = await log.ListAsync(LogRead, ct);
        return entries
            .Where(entry => entry.Kind is LogKinds.Warning or LogKinds.Failed)
            .Where(entry => entry.TimeUtc > afterUtc)
            .ToList();
    }

    // The try is saved before the call, so a call that hangs or fails is not repeated every minute. A failure goes to the
    // add-on log only: a problem in the action log would ask for a notification of its own.
    async Task TellAsync(string service, List<LogEntry> problems, DateTimeOffset nowUtc, CancellationToken ct)
    {
        await store.ChangeAsync(saved => saved.NotifyTriedUtc = nowUtc, ct);

        var message = MessageOf(problems);
        try
        {
            await homeAssistant.CallServiceAsync(NotifyTargets.Domain, NotifyTargets.ServiceOf(service),
                new { title = Title, message, data = new { url = AgentActionNotifier.OpenUrl, clickAction = AgentActionNotifier.OpenUrl } }, ct);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Home Assistant could not send the problems to {Service}. It is tried again in {Minutes} minutes.", service, Gap.TotalMinutes);
            return;
        }

        var newestUtc = problems.Max(problem => problem.TimeUtc);
        await store.ChangeAsync(saved => saved.NotifiedUtc = newestUtc, ct);
        await log.AddAsync(SentEntry(service, message, nowUtc), ct);
    }

    static string MessageOf(List<LogEntry> problems)
    {
        var lines = problems.Take(MaxShown).Select(problem => problem.Message).ToList();
        var more = problems.Count - lines.Count;
        if (more > 0)
        {
            lines.Add($"And {more} more. Open Grubbling to see them.");
        }

        return string.Join("\n", lines);
    }

    static LogEntry SentEntry(string service, string message, DateTimeOffset nowUtc)
    {
        return new LogEntry
        {
            TimeUtc = nowUtc,
            Kind = LogKinds.AgentNotify,
            AgentName = "Grubbling",
            Title = Title,
            Message = message,
            Details = [new LogDetail("Sent to", service)]
        };
    }
}
