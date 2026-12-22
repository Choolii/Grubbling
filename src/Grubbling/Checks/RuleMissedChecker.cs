using System.Globalization;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.Checks;

// Writes down the time rules that did not run. It runs in the executor tick, once for each trigger time, because each tick
// looks at a span of time that does not overlap the last. Only rules with no conditions are judged, because the conditions
// may simply not have held. Transient: it reads the clock and the stores.
public sealed class RuleMissedChecker(
    InstructionStore instructions,
    RuleRunStore runs,
    ActionLog log,
    HomeClock clock,
    SocketHealth socket,
    GrubblingSettings settings,
    AgentEvents events,
    TimeProvider timeProvider)
{
    public async Task CheckAsync(DateTime fromLocal, DateTime toLocal, CancellationToken ct)
    {
        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return;
        }

        // Without a socket, events are not arriving, so a run cannot be seen and nothing is judged now.
        var upSince = socket.UpSince;
        if (upSince is null)
        {
            return;
        }

        var upSinceLocal = LocalOf(upSince.Value, zone);
        foreach (var instruction in (await instructions.ListAsync(ct)).Where(IsTimeRuleWithoutConditions))
        {
            if (instruction.Rule?.AllTriggers is not [{ } trigger])
            {
                continue;
            }

            foreach (var triggerTime in RuleMissedRuns.TriggerTimesWhoseDeadlineFellIn(trigger, fromLocal, toLocal))
            {
                // A run during an outage of the socket was never seen. Only a trigger time the socket was up for is judged.
                if (upSinceLocal > triggerTime)
                {
                    continue;
                }

                await CheckTriggerTimeAsync(instruction, triggerTime, zone, ct);
            }
        }
    }

    async Task CheckTriggerTimeAsync(Instruction instruction, DateTime triggerTime, TimeZoneInfo zone, CancellationToken ct)
    {
        // The same fallback as the goal checks: a rule switched on before ActivatedUtc was kept has no activation time,
        // so its last save stands in. A rule with no activation time at all is not judged.
        var activated = GoalCheckRunner.ActivationOf(instruction);
        if (activated is null || LocalOf(activated.Value, zone) > triggerTime)
        {
            return;
        }

        var deadline = triggerTime + RuleMissedRuns.MissedAfter;
        var stored = await runs.RunsOfAsync(instruction.Id, ct);
        if (stored.Any(run => IsWithin(LocalOf(run.FiredUtc, zone), triggerTime, deadline)))
        {
            return;
        }

        await RecordMissedAsync(instruction, triggerTime, zone, ct);
    }

    async Task RecordMissedAsync(Instruction instruction, DateTime triggerTime, TimeZoneInfo zone, CancellationToken ct)
    {
        var missed = new RuleRun
        {
            InstructionId = instruction.Id,
            FiredUtc = UtcOf(triggerTime, zone),
            DryRun = settings.DryRun || instruction.PreviewOnly,
            Missed = true
        };

        await runs.AddAsync(missed, ct);

        var time = triggerTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        var entry = new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.Warning,
            InstructionId = instruction.Id,
            Message = $"The rule did not run at {time}, so its automation in Home Assistant may be off or failing."
        };

        await log.AddAsync(entry, ct);
        if (!instruction.PreviewOnly)
        {
            events.Publish(GrubblingEventKinds.RuleMissed, $"{instruction.Summary ?? instruction.Text} did not run at {time}");
        }
    }

    // Only the active time rules with no conditions. The others are never judged as missed.
    static bool IsTimeRuleWithoutConditions(Instruction instruction)
    {
        var rule = instruction.Rule;
        return instruction.Status == InstructionStatus.Active
            && rule?.AllTriggers is [{ Type: RuleTypes.Time }]
            && rule.Conditions is null or { Count: 0 };
    }

    // The span is inclusive at both ends, so a run that came in right at the deadline still counts.
    static bool IsWithin(DateTime time, DateTime start, DateTime end)
    {
        return time >= start && time <= end;
    }

    static DateTime LocalOf(DateTimeOffset utc, TimeZoneInfo zone)
    {
        return TimeZoneInfo.ConvertTime(utc, zone).DateTime;
    }

    // A local time that does not exist (a spring-forward gap) has no real offset. The standard offset is used then, so the
    // stored time is at most an hour off, and the comparisons above use the local time again.
    static DateTimeOffset UtcOf(DateTime local, TimeZoneInfo zone)
    {
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }
}
