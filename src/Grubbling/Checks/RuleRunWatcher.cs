using Grubbling.Automations;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.Checks;

// Watches what the rules did. Each rule is a Home Assistant automation, so Home Assistant runs it, and tells Grubbling
// when it ran (automation_triggered). This records each run, and checks about 30 seconds later that the devices followed.
// Missed time runs are noted by RuleMissedChecker. Transient: the executor's scope creates it.
public sealed class RuleRunWatcher(
    InstructionStore instructions,
    RuleRunStore runs,
    PendingRuleChecks pending,
    StateCache states,
    LoopGuard loopGuard,
    AutomationSync automations,
    AutomationGate gate,
    ActionLog log,
    GrubblingSettings settings,
    TimeProvider timeProvider)
{
    // Long enough for the device to finish moving, short enough that the check still means something.
    public static readonly TimeSpan FollowThroughDelay = TimeSpan.FromSeconds(30);

    // Home Assistant ran the automation of a rule. The run is written down, and a rule that keeps firing is stopped.
    public async Task OnFiredAsync(AutomationFired fired, CancellationToken ct)
    {
        var instructionId = AutomationBuilder.InstructionIdOf(fired.AutomationId);
        if (instructionId is null)
        {
            return;
        }

        var instruction = await instructions.GetAsync(instructionId, ct);
        if (instruction?.Rule is null || instruction.Status != InstructionStatus.Active || instruction.PreviewOnly != fired.IsPreview)
        {
            // The automation of an instruction that is not active. The sync pass removes it.
            return;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var blockedBy = fired.IsPreview && !string.IsNullOrWhiteSpace(fired.BlockedBy) ? fired.BlockedBy : null;
        var run = new RuleRun
        {
            InstructionId = instructionId,
            FiredUtc = nowUtc,
            ContextId = fired.ContextId,
            DryRun = settings.DryRun || fired.IsPreview,
            BlockedBy = blockedBy,
            Actions = blockedBy is null ? RuleFollowThrough.ExpectedActions(instruction.Rule.Actions ?? []) : []
        };

        await runs.AddAsync(run, ct);
        if (blockedBy is not null)
        {
            return;
        }

        // The same kind of line as before rules became automations, so Today's Activity reads the same.
        var entry = new LogEntry
        {
            TimeUtc = nowUtc,
            Kind = run.DryRun ? LogKinds.DryRun : LogKinds.Ran,
            InstructionId = instructionId,
            Message = $"Rule: {instruction.Summary ?? instruction.Text}"
        };

        await log.AddAsync(entry, ct);

        // Dry run calls no device, so nothing is expected to follow, and nothing is checked.
        if (!run.DryRun)
        {
            pending.Add(run, nowUtc + FollowThroughDelay);
        }

        // Dry run still fires the automation the same way, so it counts for the loop guard too.
        if (!fired.IsPreview && loopGuard.RecordFire(instructionId, nowUtc))
        {
            await StopLoopingRuleAsync(instructionId, fired.EntityId, nowUtc, ct);
        }
    }

    // Reads the devices of every run that is due, and stores what they did.
    public async Task CheckFollowThroughAsync(DateTimeOffset nowUtc, CancellationToken ct)
    {
        foreach (var run in pending.TakeDue(nowUtc))
        {
            var judged = run with { Actions = RuleFollowThrough.Judge(run.Actions, states.Get) };
            await runs.UpdateAsync(judged, ct);
        }
    }

    // A looping rule must stop at once. It is paused, and its automation is turned off rather than deleted, so the automation
    // stays in Home Assistant where the user can see why it looped. A hand-edited automation is not deleted here either, and
    // the flag is left as it was, so the card still offers its two choices.
    async Task StopLoopingRuleAsync(string instructionId, string automationEntityId, DateTimeOffset nowUtc, CancellationToken ct)
    {
        await gate.RunAsync(async () =>
        {
            await loopGuard.PauseAsync(instructionId, nowUtc, ct);
            await automations.TurnOffAsync(automationEntityId, ct);
        }, ct);
    }
}
