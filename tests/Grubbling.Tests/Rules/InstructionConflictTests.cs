using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

// A conflict warning says two rules change the same device. It is worked out when an instruction is read, so it goes away
// as soon as the other rule is paused or deleted.
public sealed class InstructionConflictTests
{
    const string Device = "switch.floor_heat";

    [Fact]
    public async Task Conflict_IsShown_WhileTheOtherRuleIsLive()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var ready = await SaveRuleAsync(rig, InstructionStatus.Ready, "Heat when cold");
        await SaveRuleAsync(rig, InstructionStatus.Active, "Heat at night");

        var instruction = await rig.Service.GetAsync(ready.Id);

        Assert.Contains($"{Device} is also changed by \"Heat at night\" (active).", Assert.Single(instruction.Warnings));
    }

    [Fact]
    public async Task Conflict_GoesAway_WhenTheOtherRuleIsPaused()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var ready = await SaveRuleAsync(rig, InstructionStatus.Ready, "Heat when cold");
        var active = await SaveRuleAsync(rig, InstructionStatus.Active, "Heat at night");

        await rig.Service.PauseAsync(active.Id);

        var instruction = await rig.Service.GetAsync(ready.Id);
        Assert.Empty(instruction.Warnings);
    }

    [Fact]
    public async Task Conflict_GoesAway_WhenTheOtherRuleIsDeleted()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var ready = await SaveRuleAsync(rig, InstructionStatus.Ready, "Heat when cold");
        var active = await SaveRuleAsync(rig, InstructionStatus.Active, "Heat at night");
        await rig.Service.PauseAsync(active.Id);
        await rig.Service.DeleteAsync(active.Id);

        var listed = await rig.Service.ListAsync();

        Assert.Empty(listed.Single(instruction => instruction.Id == ready.Id).Warnings);
    }

    [Fact]
    public async Task ListAsync_ShowsTheCurrentConflicts_ForEachRule()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var ready = await SaveRuleAsync(rig, InstructionStatus.Ready, "Heat when cold");
        await SaveRuleAsync(rig, InstructionStatus.Active, "Heat at night");

        var listed = await rig.Service.ListAsync();

        Assert.Single(listed.Single(instruction => instruction.Id == ready.Id).Warnings);
    }

    [Fact]
    public async Task AConflictStoredByAnOlderVersion_IsNotShown()
    {
        // Instructions saved before conflicts were worked out on read still carry the old warning. It must not show.
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var ready = await SaveRuleAsync(rig, InstructionStatus.Ready, "Heat when cold");
        ready.Warnings = [$"{Device} is also changed by \"Heat at night\" (active). The two may fight over it."];
        await rig.Store.SaveAsync(ready);

        var instruction = await rig.Service.GetAsync(ready.Id);

        Assert.Empty(instruction.Warnings);
    }

    // Saves a rule on the same device as every other rule in these tests.
    [Fact]
    public async Task Conflict_IsShown_WhenAnAdjustmentChangesTheSameDevice()
    {
        // An adjustment changes a device's setting, so a rule on that device fights with it, the same as with another rule.
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, "unused");
        var rule = new Instruction
        {
            Text = "Heat pump on at 06:30",
            Summary = "Heat pump on at 06:30",
            Status = InstructionStatus.Ready,
            Rule = RuleFixtures.ActionRule("climate.turn_on", "climate.heat_pump")
        };
        await rig.Store.SaveAsync(rule);
        var adjustment = new Instruction
        {
            Text = "Save money",
            Summary = "Lower the heat pump",
            Status = InstructionStatus.Active,
            ActivatedUtc = DateTimeOffset.UtcNow,
            Adjustment = new Adjustment { EntityId = "climate.heat_pump", MinValue = 17m, MaxValue = 21m, Intent = "Save money." }
        };
        await rig.Store.SaveAsync(adjustment);

        var instruction = await rig.Service.GetAsync(rule.Id);

        Assert.Contains("climate.heat_pump is also changed by \"Lower the heat pump\" (active).", Assert.Single(instruction.Warnings));
    }

    static async Task<Instruction> SaveRuleAsync(InstructionRig rig, string status, string summary)
    {
        var instruction = new Instruction
        {
            Text = summary,
            Summary = summary,
            Status = status,
            Rule = RuleFixtures.ActionRule("switch.turn_on", Device),
            ActivatedUtc = status == InstructionStatus.Active ? DateTimeOffset.UtcNow : null
        };

        await rig.Store.SaveAsync(instruction);
        return instruction;
    }
}
