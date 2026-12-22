using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Settings;

namespace Grubbling.Agents;

// Tells the agent's notify targets that the agent asks to act, with a link that opens Grubbling. It is sent even when the notify
// tool is not ticked, because asking is part of acting. Nothing is sent in a dry run, or when the agent has no targets. A target
// that Home Assistant refuses is logged, and the others still hear about it.
public sealed class AgentActionNotifier(
    HomeAssistantClient homeAssistant,
    AgentActionDescriber describer,
    ActionLog log,
    GrubblingSettings settings,
    TimeProvider timeProvider,
    ILogger<AgentActionNotifier> logger)
{
    // The address a tap on the notification opens: the Grubbling page in Home Assistant.
    public const string OpenUrl = "/local_grubbling";

    public async Task NotifyAsync(Agent agent, AgentActionRequest request, CancellationToken ct)
    {
        if (settings.DryRun || agent.NotifyTargets.Count == 0)
        {
            return;
        }

        var title = $"{agent.Name} asks to act";
        var message = $"{await describer.SubjectAsync(request, ct)}. {request.Reason} Open Grubbling to approve.";
        var sentTo = await SendAsync(agent.NotifyTargets, title, message, ct);
        if (sentTo.Count == 0)
        {
            return;
        }

        await log.AddAsync(new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.AgentNotify,
            AgentId = agent.Id,
            AgentName = agent.Name,
            Title = title,
            Message = message,
            RequestId = request.Id,
            Details = [new LogDetail("Sent to", string.Join(", ", sentTo))]
        }, ct);
    }

    // Every target is tried, so one that is down does not keep the others from hearing. The ones that got it are returned.
    async Task<List<string>> SendAsync(List<string> targets, string title, string message, CancellationToken ct)
    {
        var sent = new List<string>();
        foreach (var target in targets)
        {
            try
            {
                await homeAssistant.CallServiceAsync(NotifyTargets.Domain, NotifyTargets.ServiceOf(target),
                    new { title, message, data = new { url = OpenUrl, clickAction = OpenUrl } }, ct);
                sent.Add(target);
            }
            catch (HttpRequestException ex)
            {
                logger.LogWarning(ex, "Home Assistant could not tell {Target} that an agent asks to act.", target);
            }
        }

        return sent;
    }
}
