using Grubbling.Executor;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Executor;

public sealed class PlanQueueTests
{
    static readonly DateTimeOffset NowUtc = InstructionRig.NowUtc;

    [Fact]
    public async Task ListAsync_IsEmpty_WhenNothingIsPlanned()
    {
        using var folder = new TempDirectory();
        var queue = new PlanQueue(TestSettings.For(folder.Folder));

        Assert.Empty(await queue.ListAsync());
    }

    [Fact]
    public async Task ListAsync_ReturnsTheSoonestFirst()
    {
        using var folder = new TempDirectory();
        var queue = new PlanQueue(TestSettings.For(folder.Folder));
        await queue.ReplaceForInstructionAsync("inst0001", [
            Planned("inst0001", NowUtc.AddHours(2), "late"),
            Planned("inst0001", NowUtc.AddHours(1), "early")
        ]);

        var items = await queue.ListAsync();

        Assert.Equal(["early", "late"], items.Select(item => item.Reason));
    }

    [Fact]
    public async Task ReplaceForInstruction_ReplacesOnlyThatInstructionsActions()
    {
        using var folder = new TempDirectory();
        var queue = new PlanQueue(TestSettings.For(folder.Folder));
        await queue.ReplaceForInstructionAsync("inst0001", [Planned("inst0001", NowUtc.AddHours(1), "old one")]);
        await queue.ReplaceForInstructionAsync("inst0002", [Planned("inst0002", NowUtc.AddHours(1), "other")]);

        await queue.ReplaceForInstructionAsync("inst0001", [Planned("inst0001", NowUtc.AddHours(3), "new one")]);

        var reasons = (await queue.ListAsync()).Select(item => item.Reason).ToList();
        Assert.Equal(["other", "new one"], reasons);
    }

    [Fact]
    public async Task ReplaceForInstruction_Throws_WhenAnActionNamesAnotherInstruction()
    {
        using var folder = new TempDirectory();
        var queue = new PlanQueue(TestSettings.For(folder.Folder));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            queue.ReplaceForInstructionAsync("inst0001", [Planned("inst0002", NowUtc.AddHours(1), "wrong owner")]));

        Assert.Empty(await queue.ListAsync());
    }

    [Fact]
    public async Task RemoveForInstruction_DropsOnlyThatInstructionAndCountsThem()
    {
        using var folder = new TempDirectory();
        var queue = new PlanQueue(TestSettings.For(folder.Folder));
        await queue.ReplaceForInstructionAsync("inst0001", [
            Planned("inst0001", NowUtc.AddHours(1), "a"),
            Planned("inst0001", NowUtc.AddHours(2), "b")
        ]);
        await queue.ReplaceForInstructionAsync("inst0002", [Planned("inst0002", NowUtc.AddHours(1), "c")]);

        var removed = await queue.RemoveForInstructionAsync("inst0001");

        Assert.Equal(2, removed);
        Assert.Equal(["c"], (await queue.ListAsync()).Select(item => item.Reason));
    }

    [Fact]
    public async Task TakeDueAsync_ReturnsDueActionsSoonestFirst_AndRemovesThem()
    {
        using var folder = new TempDirectory();
        var queue = new PlanQueue(TestSettings.For(folder.Folder));
        await queue.ReplaceForInstructionAsync("inst0001", [
            Planned("inst0001", NowUtc.AddMinutes(-5), "second due"),
            Planned("inst0001", NowUtc.AddMinutes(-10), "first due"),
            Planned("inst0001", NowUtc.AddMinutes(5), "later")
        ]);

        var due = await queue.TakeDueAsync(NowUtc);

        Assert.Equal(["first due", "second due"], due.Select(item => item.Reason));
        Assert.Equal(["later"], (await queue.ListAsync()).Select(item => item.Reason));
    }

    [Fact]
    public async Task TakeDueAsync_ReturnsEachActionOnlyOnce()
    {
        // A due action is removed before it runs, so a second take after a crash does not repeat it.
        using var folder = new TempDirectory();
        var queue = new PlanQueue(TestSettings.For(folder.Folder));
        await queue.ReplaceForInstructionAsync("inst0001", [Planned("inst0001", NowUtc.AddMinutes(-1), "once")]);

        var first = await queue.TakeDueAsync(NowUtc);
        var second = await queue.TakeDueAsync(NowUtc);

        Assert.Single(first);
        Assert.Empty(second);
    }

    [Fact]
    public async Task TakeDueAsync_ReturnsNothing_WhenNothingIsDue()
    {
        using var folder = new TempDirectory();
        var queue = new PlanQueue(TestSettings.For(folder.Folder));
        await queue.ReplaceForInstructionAsync("inst0001", [Planned("inst0001", NowUtc.AddMinutes(1), "future")]);

        var due = await queue.TakeDueAsync(NowUtc);

        Assert.Empty(due);
        Assert.Single(await queue.ListAsync());
    }

    [Fact]
    public async Task PlannedActions_SurviveARestart()
    {
        using var folder = new TempDirectory();
        var settings = TestSettings.For(folder.Folder);
        await new PlanQueue(settings).ReplaceForInstructionAsync("inst0001", [Planned("inst0001", NowUtc.AddHours(1), "kept")]);

        var restarted = new PlanQueue(settings);

        var item = Assert.Single(await restarted.ListAsync());
        Assert.Equal("kept", item.Reason);
        Assert.Equal("switch.floor_heat", item.EntityId);
    }

    [Fact]
    public async Task TakeDueAsync_WritesNothing_WhenNothingIsDue()
    {
        // The tick asks every 15 seconds. An empty tick must not touch the disk, because every write wears the SD card.
        using var folder = new TempDirectory();
        var settings = TestSettings.For(folder.Folder);
        var queue = new PlanQueue(settings);
        await queue.ReplaceForInstructionAsync("inst0001", [Planned("inst0001", NowUtc.AddHours(1), "future")]);
        var path = Path.Combine(folder.Folder, "plan.json");
        var before = DateTime.UtcNow.AddDays(-1);
        File.SetLastWriteTimeUtc(path, before);

        await queue.TakeDueAsync(NowUtc);

        Assert.Equal(before, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public async Task TakeDueAsync_WritesWhenSomethingIsDue()
    {
        using var folder = new TempDirectory();
        var queue = new PlanQueue(TestSettings.For(folder.Folder));
        await queue.ReplaceForInstructionAsync("inst0001", [Planned("inst0001", NowUtc.AddMinutes(-1), "due")]);
        var path = Path.Combine(folder.Folder, "plan.json");
        var before = DateTime.UtcNow.AddDays(-1);
        File.SetLastWriteTimeUtc(path, before);

        await queue.TakeDueAsync(NowUtc);

        Assert.True(File.GetLastWriteTimeUtc(path) > before);
    }

    [Fact]
    public async Task ReadsSeeEveryChange_MadeBeforeThem()
    {
        // The list is cached between reads. Each save and removal must still be visible to the very next read.
        using var folder = new TempDirectory();
        var queue = new PlanQueue(TestSettings.For(folder.Folder));
        Assert.Empty(await queue.ListAsync());

        await queue.ReplaceForInstructionAsync("inst0001", [Planned("inst0001", NowUtc.AddHours(1), "first")]);
        Assert.Single(await queue.ListAsync());

        await queue.RemoveForInstructionAsync("inst0001");
        Assert.Empty(await queue.ListAsync());
    }

    static PlannedAction Planned(string instructionId, DateTimeOffset atUtc, string reason)
    {
        return new PlannedAction
        {
            InstructionId = instructionId,
            AtUtc = atUtc,
            Service = "switch.turn_on",
            EntityId = "switch.floor_heat",
            Reason = reason
        };
    }
}
