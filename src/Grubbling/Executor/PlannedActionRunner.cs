using System.Globalization;
using Microsoft.Extensions.Logging;
using Grubbling.HomeModel;

namespace Grubbling.Executor;

// Runs the planned actions that are due. A planned action that is too late is skipped and logged, never run.
// Transient: it holds the runner and the clock, which are transient too. The caller's scope creates it.
public sealed class PlannedActionRunner(
    ServiceRunner runner,
    HomeClock clock,
    ActionLog log,
    TimeProvider timeProvider,
    ILogger<PlannedActionRunner> logger)
{
    // A planned action this late is skipped. A heater switched on hours after its time is worse than none.
    // Such a delay usually means Grubbling was stopped, so the action is not run after a restart.
    public static readonly TimeSpan MaxLateness = TimeSpan.FromMinutes(15);

    // One action that fails must not stop the others that are due in the same tick.
    public async Task RunDueAsync(IEnumerable<PlannedAction> due, DateTimeOffset nowUtc, CancellationToken ct)
    {
        foreach (var action in due)
        {
            await SafeRun.RunAsync(() => RunAsync(action, nowUtc, ct), logger, LogLevel.Error, ct,
                "Planned action {ActionId} could not run.", action.Id);
        }
    }

    async Task RunAsync(PlannedAction action, DateTimeOffset nowUtc, CancellationToken ct)
    {
        if (nowUtc - action.AtUtc > MaxLateness)
        {
            await SkipLateAsync(action, ct);
            return;
        }

        var request = new ActionRequest
        {
            InstructionId = action.InstructionId,
            PreviewOnly = action.PreviewOnly,
            Service = action.Service,
            EntityId = action.EntityId,
            Data = action.Data,
            Reason = action.Reason,
            PlannedUtc = action.AtUtc
        };

        await runner.RunAsync(request, ct);
    }

    // The time is shown in the home's zone, so the user can match it with the plan they saw.
    async Task SkipLateAsync(PlannedAction action, CancellationToken ct)
    {
        var planned = await clock.ToLocalAsync(action.AtUtc, ct);
        var time = planned.ToString("HH:mm", CultureInfo.InvariantCulture);
        var call = ServiceRunner.DescribeCall(action.Service, action.EntityId);

        var entry = new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.Skipped,
            InstructionId = action.InstructionId,
            EntityId = action.EntityId,
            Service = action.Service,
            Message = $"Skipped {call}: too late, planned for {time}.",
            Details = ActionDetails.Of(action.Service, action.EntityId, time)
        };

        await log.AddAsync(entry, ct);
    }
}
