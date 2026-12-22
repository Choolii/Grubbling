using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.Automations;

// Writes, removes and checks the Home Assistant automations of rules. Grubbling owns them: it writes them, and it notices
// when someone changes or deletes one by hand. A flagged automation is never overwritten until the user chooses.
// The methods here assume the caller holds the AutomationGate, except CheckAllAsync, which takes it itself.
// Transient: it holds the typed HTTP client, so the caller's scope creates it.
public sealed class AutomationSync(
    HomeAssistantClient homeAssistant,
    InstructionStore instructions,
    AutomationLedger ledger,
    AutomationGate gate,
    ActionLog log,
    GrubblingSettings settings,
    TimeProvider timeProvider,
    ILogger<AutomationSync> logger)
{
    // Writes the automation of a rule and records its fingerprint. Returns the text the card shows when Home Assistant
    // refuses, or null when the automation was written. With replace, the old automation is deleted first. Home Assistant
    // merges a config POST into the stored one, so keys the user added would otherwise stay.
    public async Task<string?> TryWriteAsync(Instruction instruction, bool replace = false, CancellationToken ct = default)
    {
        try
        {
            var automationId = instruction.AutomationId;
            var config = AutomationBuilder.Build(instruction, settings.DryRun);

            // The ledger is written first. An entry with no automation is harmless, but an automation with no entry is never
            // cleaned up if the write fails half way.
            await ledger.AddAsync(automationId, ct);
            if (replace)
            {
                await homeAssistant.DeleteAutomationConfigAsync(automationId, ct);
            }

            await homeAssistant.SaveAutomationConfigAsync(automationId, config, ct);

            instruction.AutomationFingerprint = AutomationFingerprint.Of(config);
            instruction.AutomationFlag = null;
            instruction.AutomationError = null;
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            return $"Could not write the automation: {ex.Message}";
        }
    }

    // Removes the automation of an instruction. Always sent, because the caller only calls this for a rule that may have
    // an automation, and Home Assistant answers 400 or 404 when it is already gone.
    public async Task DeleteAsync(string instructionId, CancellationToken ct = default)
    {
        var automationId = AutomationBuilder.IdFor(instructionId);
        await homeAssistant.DeleteAutomationConfigAsync(automationId, ct);
        await ledger.RemoveAsync(automationId, ct);
    }

    public async Task RequireCurrentAsync(Instruction instruction, CancellationToken ct)
    {
        var current = await homeAssistant.GetAutomationConfigAsync(instruction.AutomationId, ct);
        if (current is null || AutomationFingerprint.Of(current) != instruction.AutomationFingerprint)
        {
            throw new InstructionStateException("Restore Grubbling's version of the automation before going live.");
        }
    }

    // Turns an automation off without deleting it. Only the loop guard uses this, so a looping automation is still there
    // to look at in Home Assistant.
    public Task TurnOffAsync(string entityId, CancellationToken ct = default)
    {
        return homeAssistant.CallServiceAsync("automation", "turn_off", new { entity_id = entityId }, ct);
    }

    // Hands the automation to the user. Only the Grubbling line goes from its description, so the rest is left as it is.
    // The caller removes the instruction. An automation that is already gone needs nothing.
    public async Task LetGoAsync(string instructionId, CancellationToken ct = default)
    {
        var automationId = AutomationBuilder.IdFor(instructionId);
        var config = await homeAssistant.GetAutomationConfigAsync(automationId, ct);
        if (config is not null)
        {
            config["description"] = AutomationBuilder.WithoutManagedLine(DescriptionOf(config));
            await homeAssistant.SaveAutomationConfigAsync(automationId, config, ct);
        }

        await ledger.RemoveAsync(automationId, ct);
    }

    // The sync pass: every active rule is compared with Home Assistant, then automations that no rule uses are removed.
    // Each instruction is read again under the gate before it is checked, so a pause made during the pass is respected.
    public async Task CheckAllAsync(CancellationToken ct = default)
    {
        var activeIds = (await instructions.ListAsync(ct)).Where(IsActiveRule).Select(instruction => instruction.Id).ToList();
        foreach (var instructionId in activeIds)
        {
            await SafeRun.RunAsync(() => gate.RunAsync(() => CheckInstructionAsync(instructionId, ct), ct), logger, LogLevel.Warning, ct,
                "Could not check the automation of instruction {InstructionId}.", instructionId);
        }

        foreach (var automationId in await ledger.ListAsync(ct))
        {
            await SafeRun.RunAsync(() => gate.RunAsync(() => RemoveOrphanAsync(automationId, ct), ct), logger, LogLevel.Warning, ct,
                "Could not remove the automation {AutomationId}.", automationId);
        }
    }

    static bool IsActiveRule(Instruction instruction)
    {
        return instruction.Status == InstructionStatus.Active && instruction.Rule is not null;
    }

    async Task CheckInstructionAsync(string instructionId, CancellationToken ct)
    {
        var instruction = await instructions.GetAsync(instructionId, ct);
        if (instruction is null || !IsActiveRule(instruction))
        {
            return;
        }

        await CheckRuleAsync(instruction, ct);
    }

    async Task CheckRuleAsync(Instruction instruction, CancellationToken ct)
    {
        var current = await homeAssistant.GetAutomationConfigAsync(instruction.AutomationId, ct);
        if (current is null)
        {
            await CheckMissingAsync(instruction, ct);
            return;
        }

        await CheckPresentAsync(instruction, current, ct);
    }

    // Never written by Grubbling means the automation was never there, so it is written now. Written before means someone
    // deleted it in Home Assistant, which is flagged and left alone.
    async Task CheckMissingAsync(Instruction instruction, CancellationToken ct)
    {
        if (instruction.AutomationFingerprint is null)
        {
            await RewriteAsync(instruction, ct);
            return;
        }

        await FlagAsync(instruction, AutomationFlags.Deleted, ct);
    }

    // The automation is in Home Assistant. If it no longer matches what Grubbling wrote, it is flagged and not overwritten.
    // If it matches, an old flag is cleared, and the automation is written again when the settings would write something else,
    // such as a changed dry run.
    async Task CheckPresentAsync(Instruction instruction, JsonObject current, CancellationToken ct)
    {
        var written = instruction.AutomationFingerprint;
        if (written is not null && AutomationFingerprint.Of(current) != written)
        {
            await FlagAsync(instruction, AutomationFlags.Changed, ct);
            return;
        }

        var flagCleared = instruction.AutomationFlag is not null;
        instruction.AutomationFlag = null;

        var wanted = AutomationFingerprint.Of(AutomationBuilder.Build(instruction, settings.DryRun));
        if (written is null || wanted != written)
        {
            await RewriteAsync(instruction, ct);
            return;
        }

        if (flagCleared)
        {
            await instructions.SaveAsync(instruction, ct);
        }
    }

    // Writes the automation again. A refusal is kept on the instruction, so the card shows it, and it is logged too,
    // so the sync never fails without a trace.
    async Task RewriteAsync(Instruction instruction, CancellationToken ct)
    {
        instruction.AutomationError = await TryWriteAsync(instruction, ct: ct);
        if (instruction.AutomationError is not null)
        {
            await WarnAsync(instruction.Id, instruction.AutomationError, ct);
        }

        await instructions.SaveAsync(instruction, ct);
    }

    // Sets the flag and writes one log line. A flag that is already set is not logged again.
    async Task FlagAsync(Instruction instruction, string flag, CancellationToken ct)
    {
        if (instruction.AutomationFlag == flag)
        {
            return;
        }

        instruction.AutomationFlag = flag;
        await instructions.SaveAsync(instruction, ct);

        var name = instruction.Summary ?? instruction.Text;
        var message = flag == AutomationFlags.Changed
            ? $"\"{name}\" was changed in Home Assistant. Grubbling will not overwrite it until you choose."
            : $"\"{name}\" was deleted in Home Assistant. Grubbling will not write it again until you choose.";

        await WarnAsync(instruction.Id, message, ct);
    }

    // An automation Grubbling wrote, whose rule is gone, is removed. A paused rule keeps its automation only when the loop
    // guard turned it off, so a paused rule is left alone. Each instruction is read again here, under the gate.
    async Task RemoveOrphanAsync(string automationId, CancellationToken ct)
    {
        var instructionId = AutomationBuilder.InstructionIdOf(automationId);
        var instruction = instructionId is null ? null : await instructions.GetAsync(instructionId, ct);
        if (instruction?.Status is InstructionStatus.Active or InstructionStatus.Paused)
        {
            return;
        }

        await homeAssistant.DeleteAutomationConfigAsync(automationId, ct);
        await ledger.RemoveAsync(automationId, ct);
        await WarnAsync(instructionId, $"Removed the automation {automationId}, because no rule uses it any more.", ct);
    }

    async Task WarnAsync(string? instructionId, string message, CancellationToken ct)
    {
        var entry = new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.Warning,
            InstructionId = instructionId,
            Message = message
        };

        await log.AddAsync(entry, ct);
    }

    static string DescriptionOf(JsonObject config)
    {
        return config["description"]?.GetValue<string>() ?? string.Empty;
    }
}
