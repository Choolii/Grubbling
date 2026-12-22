using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Expectations;

// Checks that a device did what Grubbling asked of it, a couple of minutes after the call, with no AI. A sauna's heat pump
// once took a set_temperature with a mode in it and stayed off all night, and nothing noticed. A device that does not
// follow is written in the log, and the call is tried once more. Transient: the executor's tick creates it.
public sealed class StateFollowThrough(
    PendingStateChecks pending,
    StateCache states,
    OverrideTracker overrides,
    ServiceRunner runner,
    ActionLog log,
    AgentEvents events)
{
    // Long enough for a device that answers through the cloud, short enough that a run still has time to do its work.
    public static readonly TimeSpan Delay = TimeSpan.FromMinutes(2);

    public async Task CheckAsync(DateTimeOffset nowUtc, CancellationToken ct)
    {
        foreach (var check in pending.TakeDue(nowUtc))
        {
            await CheckOneAsync(check, nowUtc, ct);
        }
    }

    async Task CheckOneAsync(PendingStateCheck check, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var expected = check.Expected;
        var state = states.Get(expected.EntityId);
        if (expected.IsMetBy(state) != false)
        {
            return;
        }

        // The person changed the device since, and their change wins. It is not a miss.
        if (await overrides.IsOverriddenAsync(expected.EntityId, nowUtc, ct))
        {
            return;
        }

        var name = state is null ? expected.EntityId : HomeOverview.ResolveName(state);
        var shown = expected.ShownBy(state);
        if (check.IsRetry)
        {
            var message = $"{name} still shows {shown}, not {expected.Words}, after a second try. Grubbling does not try again.";
            await WarnAsync(check, message, nowUtc, ct);

            // Only the second miss: the first is tried again and may still come right. An agent that listens may look
            // into why, such as the troubleshooter (see ReadyMadeAgents).
            events.Publish(GrubblingEventKinds.ExpectationMissed, $"{message} The call was {check.Request.Service}{InstructionText(check)}.");
            return;
        }

        await WarnAsync(check, $"{name} shows {shown}, not {expected.Words}, two minutes after Grubbling asked for it. Grubbling tries once more.", nowUtc, ct);

        var retry = check.Request with { IsRetry = true, Reason = $"Second try: {check.Request.Reason}" };
        await runner.RunAsync(retry, ct);
    }

    static string InstructionText(PendingStateCheck check)
    {
        return string.IsNullOrEmpty(check.Request.InstructionId) ? string.Empty : $", for instruction {check.Request.InstructionId}";
    }

    async Task WarnAsync(PendingStateCheck check, string message, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var entry = new LogEntry
        {
            TimeUtc = nowUtc,
            Kind = LogKinds.Warning,
            InstructionId = string.IsNullOrEmpty(check.Request.InstructionId) ? null : check.Request.InstructionId,
            EntityId = check.Expected.EntityId,
            Service = check.Request.Service,
            Message = message,
            AgentId = check.Request.AgentId
        };

        await log.AddAsync(entry, ct);
    }
}
