using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

// Two instructions that turn the floor heat on fight over it, so the newer one is merged into the older one.
public sealed class InstructionMergerTests
{
    const string Older = "Floor heat on at 06:30";
    const string Newer = "Floor heat on at 07:00 on weekdays";

    [Fact]
    public async Task TwoInstructionsForOneDevice_KnowOfEachOther()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule);
        var older = await rig.Service.CreateAsync(Older);
        var newer = await rig.Service.CreateAsync(Newer);

        var read = await rig.Service.GetAsync(newer.Id);

        var shared = Assert.Single(read.SameDevice);
        Assert.Equal(older.Id, shared.Id);
        Assert.Equal("switch.floor_heat", shared.EntityId);
    }

    [Fact]
    public async Task Merge_DraftsBothTextsAsOne_IntoTheOlder_AndDeletesTheNewer()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule);
        var older = await rig.Service.CreateAsync(Older);
        var newer = await rig.Service.CreateAsync(Newer);

        var merged = await new InstructionMerger(rig.Service).MergeAsync(newer.Id, older.Id);

        Assert.Equal(older.Id, merged.Id);
        Assert.Equal($"{Older}\n\n{Newer}", merged.Text);
        Assert.Equal(InstructionStatus.Ready, merged.Status);
        Assert.Null(await rig.Store.GetAsync(newer.Id));
        Assert.Contains("""{"role":"user","content":"Floor heat on at 06:30\n\nFloor heat on at 07:00 on weekdays"}""", rig.LlmHandler.Body);
    }

    [Fact]
    public async Task Merge_IsRefused_ForInstructionsOnDifferentDevices()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule, DraftReplies.WaterHeaterGoal);
        var floor = await rig.Service.CreateAsync(Older);
        var water = await rig.Service.CreateAsync("Heat the water before 06:30");

        await Assert.ThrowsAsync<InstructionStateException>(() => new InstructionMerger(rig.Service).MergeAsync(water.Id, floor.Id));

        Assert.NotNull(await rig.Store.GetAsync(water.Id));
        Assert.Equal(Older, (await rig.Store.GetAsync(floor.Id))!.Text);
    }

    // Too long together: refused before anything is paused or drafted, so both stay as they were.
    [Fact]
    public async Task Merge_IsRefused_WhenTheTwoTextsAreTooLongTogether()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule, DraftReplies.FloorHeatRule);
        var older = await rig.Service.CreateAsync(Older + " " + new string('x', InstructionService.MaxTextLength * 6 / 10));
        var newer = await rig.Service.CreateAsync(Newer + " " + new string('y', InstructionService.MaxTextLength * 6 / 10));

        await Assert.ThrowsAsync<InstructionInputException>(() => new InstructionMerger(rig.Service).MergeAsync(newer.Id, older.Id));

        Assert.NotNull(await rig.Store.GetAsync(newer.Id));
        Assert.Equal(InstructionStatus.Ready, (await rig.Store.GetAsync(older.Id))!.Status);
    }
}
