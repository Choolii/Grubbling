using Grubbling.Automations;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Rules;

namespace Grubbling.Switches;

// Says what turned a device on or off. Home Assistant's context tells an automation's change apart. Grubbling's own calls are
// told apart by timing, the same way ManualChangeHandler tells a person's change apart. A person is someone with a user id in
// Home Assistant. Anything else changed by itself, or from outside Home Assistant.
public sealed class SwitchCauses(AutomationContexts contexts, OverrideTracker overrides, InstructionStore instructions)
{
    public async Task<SwitchCause> CauseOfAsync(StateChange change, CancellationToken ct)
    {
        // An automation's own change carries its context. A service call made from inside the automation is one step below
        // it, so the parent is checked as well.
        var run = contexts.Find(change.ContextId) ?? contexts.Find(change.ParentId);
        if (run is not null)
        {
            return await AutomationCauseAsync(run, ct);
        }

        // Checked before the person. Home Assistant can give Grubbling's own calls the user of its token, so the user id alone
        // would wrongly name a person.
        if (overrides.IsOwnCall(change))
        {
            return new SwitchCause(SwitchCauseKinds.Grubbling, null, null);
        }

        if (!string.IsNullOrWhiteSpace(change.UserId))
        {
            return new SwitchCause(SwitchCauseKinds.Person, null, null);
        }

        return new SwitchCause(SwitchCauseKinds.Device, null, null);
    }

    async Task<SwitchCause> AutomationCauseAsync(AutomationRun run, CancellationToken ct)
    {
        var instructionId = AutomationBuilder.InstructionIdOf(run.AutomationId);
        if (instructionId is null)
        {
            return new SwitchCause(SwitchCauseKinds.Automation, run.Name, null);
        }

        // A Grubbling rule is named by its own words, so the log reads as what the user wrote.
        var instruction = await instructions.GetAsync(instructionId, ct);
        var name = instruction is null ? run.Name : instruction.Summary ?? instruction.Text;
        return new SwitchCause(SwitchCauseKinds.Automation, name, instructionId);
    }
}
