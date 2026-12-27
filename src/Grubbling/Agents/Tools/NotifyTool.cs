using System.Text.Json;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Reviews;
using Grubbling.Settings;

namespace Grubbling.Agents;

// Sends a notification through Home Assistant's notify services, to the targets the user picked for the agent. The targets
// come from the agent, never from the AI, and only notify services are ever called. Every notification that goes out is
// written to the log, and the day has a cap in code, so an agent that keeps wanting to speak is held back by the code.
public sealed class NotifyTool(HomeAssistantClient homeAssistant, ActionLog log, GrubblingSettings settings, TimeProvider timeProvider) : IAgentTool
{
    public const string ToolName = "notify";

    public const int MaxTitleLength = 60;

    public const int MaxMessageLength = 500;

    // The most notifications one agent may send in one local day. A dry run and a test run are not counted.
    public const int DailyLimit = 5;

    public string Name => ToolName;

    public string Description => "Send a notification to the people the agent was given. Only when a person should know now.";

    public string Level => AgentToolLevels.Say;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "title": { "type": "string", "description": "In English, at most 60 characters" },
            "message": { "type": "string", "description": "In English, at most 500 characters" }
          },
          "required": ["title", "message"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var title = AgentArguments.Text(arguments, "title")?.Trim();
        var message = AgentArguments.Text(arguments, "message")?.Trim();
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(message))
        {
            return AgentAnswer.Error("title and message are needed: the notification's heading and its text.");
        }

        if (title.Length > MaxTitleLength)
        {
            return AgentAnswer.Error($"title is at most {MaxTitleLength} characters.");
        }

        if (message.Length > MaxMessageLength)
        {
            return AgentAnswer.Error($"message is at most {MaxMessageLength} characters.");
        }

        var targets = context.Agent.NotifyTargets;
        if (targets.Count == 0)
        {
            return AgentAnswer.Error("The agent has no one to notify. Pick who gets the agent's notifications.");
        }

        // The targets are checked again here, so this tool can never call anything but a notify service.
        if (targets.Any(target => !NotifyTargets.IsTarget(target)))
        {
            return AgentAnswer.Error("A target is not a notify service, so nothing was sent.");
        }

        if (context.TestRun)
        {
            return AgentAnswer.Json(new { ok = true, testRun = true });
        }

        if (settings.DryRun)
        {
            await WriteDryRunAsync(title, targets, context, ct);
            return AgentAnswer.Json(new { ok = true, dryRun = true });
        }

        if (await SentTodayAsync(context, ct) >= DailyLimit)
        {
            return AgentAnswer.Error($"The agent has sent {DailyLimit} notifications today. Write a note instead.");
        }

        return await SendAsync(title, message, targets, context, ct);
    }

    // Every target is tried, so one that is down does not keep the others from hearing. The ones that did go out are logged, and
    // the answer says who got it and who did not, so the agent can say so in its summary.
    async Task<string> SendAsync(string title, string message, List<string> targets, AgentToolContext context, CancellationToken ct)
    {
        var sent = new List<string>();
        var failed = new List<string>();
        var reasons = new List<string>();

        foreach (var target in targets)
        {
            try
            {
                await homeAssistant.CallServiceAsync(NotifyTargets.Domain, NotifyTargets.ServiceOf(target), new { title, message }, ct);
                sent.Add(target);
            }
            catch (HttpRequestException ex)
            {
                failed.Add(target);
                reasons.Add($"{target}: {ex.Message}");
            }
        }

        if (sent.Count > 0)
        {
            await log.AddAsync(SentEntry(title, message, sent, context), CancellationToken.None);
        }

        if (failed.Count == 0)
        {
            return AgentAnswer.Json(new { ok = true, sentTo = sent });
        }

        var error = $"Home Assistant could not send to {string.Join(", ", failed)}. {string.Join(" ", reasons)}";
        return AgentAnswer.Json(new { error, sentTo = sent, failed });
    }

    LogEntry SentEntry(string title, string message, List<string> sentTo, AgentToolContext context)
    {
        return new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.AgentNotify,
            AgentId = context.Agent.Id,
            AgentName = context.Agent.Name,
            Title = title,
            Message = message,
            Details = [new LogDetail("Sent to", string.Join(", ", sentTo))]
        };
    }

    // Dry run is on, so nothing is sent. The log says what would have gone out, as a line the user can read.
    async Task WriteDryRunAsync(string title, List<string> targets, AgentToolContext context, CancellationToken ct)
    {
        await log.AddAsync(new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.DryRun,
            AgentId = context.Agent.Id,
            AgentName = context.Agent.Name,
            Title = title,
            Message = $"Would notify {string.Join(", ", targets)}: {title}"
        }, ct);
    }

    // The notifications this agent sent today, counted from the log, in the home's day. The cap is per agent id, so renaming the agent does not start the day again.
    async Task<int> SentTodayAsync(AgentToolContext context, CancellationToken ct)
    {
        var today = ReviewClock.LocalDay(timeProvider.GetUtcNow(), context.Zone);
        var entries = await log.ListAsync(ActionLog.MaxEntries, ct);

        return entries.Count(entry =>
            entry.Kind == LogKinds.AgentNotify
            && entry.RequestId is null
            && entry.AgentId == context.Agent.Id
            && ReviewClock.LocalDay(entry.TimeUtc, context.Zone) == today);
    }
}
