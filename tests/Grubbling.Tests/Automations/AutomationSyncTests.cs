using System.Net;
using System.Text.Json.Nodes;
using Grubbling.Automations;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Automations;

public sealed class AutomationSyncTests
{
    [Fact]
    public async Task TryWrite_PutsTheAutomationInHomeAssistant_AndRemembersIt()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync();

        var error = await rig.Sync.TryWriteAsync(instruction);

        Assert.Null(error);
        Assert.True(rig.Automations.Saved.ContainsKey(instruction.AutomationId));
        Assert.Equal([instruction.AutomationId], await rig.Ledger.ListAsync());
        Assert.NotNull(instruction.AutomationFingerprint);
    }

    [Fact]
    public async Task TryWrite_RecordsTheLedgerEntry_BeforeTheWriteIsSent()
    {
        // An entry with no automation is harmless. An automation with no entry would never be cleaned up.
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder) { RefuseWrites = true };
        var instruction = await rig.SaveActiveRuleAsync();

        await rig.Sync.TryWriteAsync(instruction);

        Assert.Equal([instruction.AutomationId], await rig.Ledger.ListAsync());
    }

    [Fact]
    public async Task Delete_RemovesTheAutomation_AndForgetsIt()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync();
        await rig.Sync.TryWriteAsync(instruction);

        await rig.Sync.DeleteAsync(instruction.Id);

        Assert.Empty(rig.Automations.Saved);
        Assert.Empty(await rig.Ledger.ListAsync());
    }

    [Fact]
    public async Task Delete_IsAlwaysSent_EvenWithoutALedgerEntry()
    {
        // The ledger can be missing an entry after a failed write, so the delete does not depend on it.
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);

        await rig.Sync.DeleteAsync("abc12345");

        Assert.Contains("DELETE /api/config/automation/config/grubbling_abc12345", rig.Handler.Calls);
    }

    [Fact]
    public async Task CheckAll_WritesAMissingAutomation_WhenGrubblingNeverWroteIt()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync();

        await rig.Sync.CheckAllAsync();

        var saved = await rig.Store.GetAsync(instruction.Id);
        Assert.True(rig.Automations.Saved.ContainsKey(instruction.AutomationId));
        Assert.NotNull(saved!.AutomationFingerprint);
        Assert.Null(saved.AutomationFlag);
    }

    [Fact]
    public async Task CheckAll_FlagsADeletedAutomation_WhenGrubblingWroteItBefore()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await WrittenAsync(rig);
        rig.Automations.Saved.Remove(instruction.AutomationId);
        var callsBefore = rig.Handler.Calls.Count;

        await rig.Sync.CheckAllAsync();

        var saved = await rig.Store.GetAsync(instruction.Id);
        Assert.Equal(AutomationFlags.Deleted, saved!.AutomationFlag);
        Assert.DoesNotContain(rig.Handler.Calls.Skip(callsBefore), call => call.StartsWith("POST ", StringComparison.Ordinal));
        Assert.Single(await Warnings(rig));
    }

    [Fact]
    public async Task CheckAll_FlagsAChangedAutomation_AndDoesNotOverwriteIt()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await WrittenAsync(rig);
        var edited = EditAlias(rig.Automations.Saved[instruction.AutomationId], "Warm the floor, by hand");
        rig.Automations.Saved[instruction.AutomationId] = edited;
        var callsBefore = rig.Handler.Calls.Count;

        await rig.Sync.CheckAllAsync();

        var saved = await rig.Store.GetAsync(instruction.Id);
        Assert.Equal(AutomationFlags.Changed, saved!.AutomationFlag);
        Assert.Equal(edited, rig.Automations.Saved[instruction.AutomationId]);
        Assert.DoesNotContain(rig.Handler.Calls.Skip(callsBefore), call => call.StartsWith("POST ", StringComparison.Ordinal));
        Assert.Single(await Warnings(rig));
    }

    [Fact]
    public async Task CheckAll_FlagsAKeyTheUserAdded_AsAChange()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await WrittenAsync(rig);
        var config = JsonNode.Parse(rig.Automations.Saved[instruction.AutomationId])!.AsObject();
        config["variables"] = new JsonObject { ["floor"] = "warm" };
        rig.Automations.Saved[instruction.AutomationId] = config.ToJsonString();

        await rig.Sync.CheckAllAsync();

        var saved = await rig.Store.GetAsync(instruction.Id);
        Assert.Equal(AutomationFlags.Changed, saved!.AutomationFlag);
    }

    [Fact]
    public async Task CheckAll_DoesNotFlagDeleted_WhenHomeAssistantAnswersSomethingOtherThanNotFound()
    {
        // A 404 from a proxy, or from Home Assistant while it starts, is not "deleted in Home Assistant". The read fails
        // instead, so the instruction keeps its state and the failure is logged.
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await WrittenAsync(rig);
        rig.Automations.Saved.Remove(instruction.AutomationId);
        rig.Automations.MissingBody = "{\"message\":\"Not Found\"}";

        await rig.Sync.CheckAllAsync();

        var saved = await rig.Store.GetAsync(instruction.Id);
        Assert.Null(saved!.AutomationFlag);
        Assert.Empty(await Warnings(rig));
    }

    [Fact]
    public async Task CheckAll_ClearsTheFlag_WhenTheAutomationMatchesAgain()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await WrittenAsync(rig);
        var original = rig.Automations.Saved[instruction.AutomationId];
        rig.Automations.Saved[instruction.AutomationId] = EditAlias(original, "Warm the floor, by hand");
        await rig.Sync.CheckAllAsync();

        rig.Automations.Saved[instruction.AutomationId] = original;
        await rig.Sync.CheckAllAsync();

        var saved = await rig.Store.GetAsync(instruction.Id);
        Assert.Null(saved!.AutomationFlag);
    }

    [Fact]
    public async Task CheckAll_RewritesTheAutomation_WhenTheDryRunChanged()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder, dryRun: false);
        var instruction = await WrittenAsync(rig);
        rig.Settings.DryRun = true;

        await rig.Sync.CheckAllAsync();

        Assert.Contains("logbook.log", rig.Automations.Saved[instruction.AutomationId]);
        var saved = await rig.Store.GetAsync(instruction.Id);
        Assert.Equal(AutomationFingerprintOf(rig.Automations.Saved[instruction.AutomationId]), saved!.AutomationFingerprint);
    }

    [Fact]
    public async Task Restore_DeletesFirst_SoKeysTheUserAddedAreGone()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await WrittenAsync(rig);
        var config = JsonNode.Parse(rig.Automations.Saved[instruction.AutomationId])!.AsObject();
        config["variables"] = new JsonObject { ["floor"] = "warm" };
        rig.Automations.Saved[instruction.AutomationId] = config.ToJsonString();
        instruction.AutomationFlag = AutomationFlags.Changed;

        var error = await rig.Sync.TryWriteAsync(instruction, replace: true);

        Assert.Null(error);
        Assert.Null(instruction.AutomationFlag);
        var restored = JsonNode.Parse(rig.Automations.Saved[instruction.AutomationId])!.AsObject();
        Assert.False(restored.ContainsKey("variables"));
        Assert.Equal("Grubbling: Floor heat on at 06:30", restored["alias"]!.GetValue<string>());
        Assert.Contains("DELETE /api/config/automation/config/grubbling_" + instruction.Id, rig.Handler.Calls);
    }

    [Fact]
    public async Task LetGo_RemovesOnlyTheGrubblingLine_AndForgetsTheAutomation()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await WrittenAsync(rig);

        await rig.Sync.LetGoAsync(instruction.Id);

        var config = JsonNode.Parse(rig.Automations.Saved[instruction.AutomationId])!.AsObject();
        Assert.Equal(string.Empty, config["description"]!.GetValue<string>());
        Assert.Equal("Grubbling: Floor heat on at 06:30", config["alias"]!.GetValue<string>());
        Assert.Empty(await rig.Ledger.ListAsync());
    }

    [Fact]
    public async Task LetGo_KeepsTheUsersOwnDescriptionLine()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await WrittenAsync(rig);
        var config = JsonNode.Parse(rig.Automations.Saved[instruction.AutomationId])!.AsObject();
        config["description"] = config["description"]!.GetValue<string>() + "\nMy own note";
        rig.Automations.Saved[instruction.AutomationId] = config.ToJsonString();

        await rig.Sync.LetGoAsync(instruction.Id);

        var stored = JsonNode.Parse(rig.Automations.Saved[instruction.AutomationId])!.AsObject();
        Assert.Equal("My own note", stored["description"]!.GetValue<string>());
    }

    [Fact]
    public async Task CheckAll_RemovesAnOrphan_AndLogsOneLine()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await WrittenAsync(rig);
        await rig.Store.DeleteAsync(instruction.Id);

        await rig.Sync.CheckAllAsync();

        Assert.Empty(rig.Automations.Saved);
        Assert.Empty(await rig.Ledger.ListAsync());
        var line = Assert.Single(await Warnings(rig));
        Assert.Contains("Removed the automation grubbling_" + instruction.Id, line);
    }

    [Fact]
    public async Task CheckAll_KeepsThePausedRulesAutomation_WhenTheLoopGuardTurnedItOff()
    {
        // A looping rule is paused and its automation is turned off, not deleted. The sweep must leave it in place.
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await WrittenAsync(rig);
        instruction.Status = InstructionStatus.Paused;
        await rig.Store.SaveAsync(instruction);

        await rig.Sync.CheckAllAsync();

        Assert.True(rig.Automations.Saved.ContainsKey(instruction.AutomationId));
        Assert.Equal([instruction.AutomationId], await rig.Ledger.ListAsync());
    }

    [Fact]
    public async Task CheckAll_KeepsTheAutomationOfAnActiveRule()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await WrittenAsync(rig);

        await rig.Sync.CheckAllAsync();

        Assert.True(rig.Automations.Saved.ContainsKey(instruction.AutomationId));
        Assert.Equal([instruction.AutomationId], await rig.Ledger.ListAsync());
    }

    [Fact]
    public async Task TryWrite_ReturnsTheReason_WhenHomeAssistantRefuses()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder) { RefuseWrites = true };
        var instruction = await rig.SaveActiveRuleAsync();

        var error = await rig.Sync.TryWriteAsync(instruction);

        Assert.NotNull(error);
        Assert.StartsWith("Could not write the automation: ", error);
        Assert.Contains("400", error);
        Assert.Null(instruction.AutomationFingerprint);
    }

    // Writes the automation of an active rule and saves the instruction with its fingerprint, the way activation does.
    static async Task<Instruction> WrittenAsync(AutomationRig rig)
    {
        var instruction = await rig.SaveActiveRuleAsync();
        Assert.Null(await rig.Sync.TryWriteAsync(instruction));
        await rig.Store.SaveAsync(instruction);
        return instruction;
    }

    static async Task<List<string>> Warnings(AutomationRig rig)
    {
        var entries = await rig.Log.ListAsync(100);
        return entries.Where(entry => entry.Kind == LogKinds.Warning).Select(entry => entry.Message).ToList();
    }

    static string EditAlias(string config, string alias)
    {
        var node = JsonNode.Parse(config)!.AsObject();
        node["alias"] = alias;
        return node.ToJsonString();
    }

    static string AutomationFingerprintOf(string config)
    {
        return AutomationFingerprint.Of(JsonNode.Parse(config)!.AsObject());
    }
}
