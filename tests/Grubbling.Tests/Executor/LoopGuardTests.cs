using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Executor;

public sealed class LoopGuardTests
{
    static readonly DateTimeOffset NowUtc = InstructionRig.NowUtc;

    [Fact]
    public void RecordFire_DoesNotTrip_UpToTheLimit()
    {
        using var folder = new TempDirectory();
        var parts = Create(folder);

        for (var index = 0; index < LoopGuard.MaxFires; index++)
        {
            Assert.False(parts.Guard.RecordFire("inst0001", NowUtc));
        }
    }

    [Fact]
    public void RecordFire_Trips_OnTheEleventhFireInTheWindow()
    {
        using var folder = new TempDirectory();
        var parts = Create(folder);
        FireTimes(parts.Guard, "inst0001", LoopGuard.MaxFires, NowUtc);

        Assert.True(parts.Guard.RecordFire("inst0001", NowUtc));
    }

    [Fact]
    public void RecordFire_IgnoresFiresThatAreTenMinutesOld()
    {
        using var folder = new TempDirectory();
        var parts = Create(folder);
        FireTimes(parts.Guard, "inst0001", LoopGuard.MaxFires, NowUtc);

        // Exactly ten minutes later the old fires have left the window, so this is the only fire in it.
        Assert.False(parts.Guard.RecordFire("inst0001", NowUtc.Add(LoopGuard.Window)));
    }

    [Fact]
    public void RecordFire_CountsEachInstructionSeparately()
    {
        using var folder = new TempDirectory();
        var parts = Create(folder);
        FireTimes(parts.Guard, "inst0001", LoopGuard.MaxFires, NowUtc);

        Assert.False(parts.Guard.RecordFire("inst0002", NowUtc));
    }

    [Fact]
    public void RecordFire_KeepsTripping_UntilAPauseSucceeds()
    {
        // If the pause fails, the rule must stay stopped on the next fire too. The history is only cleared by a pause.
        using var folder = new TempDirectory();
        var parts = Create(folder);
        FireTimes(parts.Guard, "inst0001", LoopGuard.MaxFires + 1, NowUtc);

        Assert.True(parts.Guard.RecordFire("inst0001", NowUtc));
    }

    [Fact]
    public async Task PauseAsync_PausesTheInstruction_AndLogsTheReason()
    {
        using var folder = new TempDirectory();
        var parts = Create(folder);
        var instruction = new Instruction { Status = InstructionStatus.Active };
        await parts.Store.SaveAsync(instruction);
        FireTimes(parts.Guard, instruction.Id, LoopGuard.MaxFires + 1, NowUtc);

        await parts.Guard.PauseAsync(instruction.Id, NowUtc);

        var saved = await parts.Store.GetAsync(instruction.Id);
        Assert.Equal(InstructionStatus.Paused, saved!.Status);

        var entry = Assert.Single(await parts.Log.ListAsync(10));
        Assert.Equal(LogKinds.Paused, entry.Kind);
        Assert.Equal(instruction.Id, entry.InstructionId);
        Assert.Equal("Fired 11 times in 10 minutes, so Grubbling paused it to stop a loop.", entry.Message);
    }

    [Fact]
    public async Task PauseAsync_RemovesTheInstructionsPlannedActions()
    {
        using var folder = new TempDirectory();
        var parts = Create(folder);
        var instruction = new Instruction { Status = InstructionStatus.Active };
        await parts.Store.SaveAsync(instruction);
        await parts.Plan.ReplaceForInstructionAsync(instruction.Id,
        [
            new PlannedAction { InstructionId = instruction.Id, AtUtc = NowUtc.AddHours(1), Service = "switch.turn_on", Reason = "later" }
        ]);

        await parts.Guard.PauseAsync(instruction.Id, NowUtc);

        Assert.Empty(await parts.Plan.ListAsync());
    }

    [Fact]
    public async Task PauseAsync_ClearsTheHistory_OnlyAfterThePauseSucceeded()
    {
        using var folder = new TempDirectory();
        var parts = Create(folder);
        var instruction = new Instruction { Status = InstructionStatus.Active };
        await parts.Store.SaveAsync(instruction);
        FireTimes(parts.Guard, instruction.Id, LoopGuard.MaxFires + 1, NowUtc);

        await parts.Guard.PauseAsync(instruction.Id, NowUtc);

        // A new activation starts with a clean count.
        Assert.False(parts.Guard.RecordFire(instruction.Id, NowUtc));
    }

    [Fact]
    public async Task PauseAsync_DoesNothing_WhenTheInstructionIsNotActive()
    {
        using var folder = new TempDirectory();
        var parts = Create(folder);
        var instruction = new Instruction { Status = InstructionStatus.Paused };
        await parts.Store.SaveAsync(instruction);

        await parts.Guard.PauseAsync(instruction.Id, NowUtc);

        Assert.Empty(await parts.Log.ListAsync(10));
    }

    [Fact]
    public async Task PauseAsync_DoesNothing_WhenTheInstructionWasDeleted()
    {
        using var folder = new TempDirectory();
        var parts = Create(folder);

        await parts.Guard.PauseAsync("gone1234", NowUtc);

        Assert.Empty(await parts.Log.ListAsync(10));
    }

    static void FireTimes(LoopGuard guard, string instructionId, int count, DateTimeOffset nowUtc)
    {
        for (var index = 0; index < count; index++)
        {
            guard.RecordFire(instructionId, nowUtc);
        }
    }

    static Parts Create(TempDirectory folder)
    {
        var settings = TestSettings.For(folder.Folder);
        var store = new InstructionStore(settings);
        var log = new ActionLog(settings, NullLogger<ActionLog>.Instance);
        var plan = new PlanQueue(settings);

        return new Parts(new LoopGuard(store, log, plan), store, log, plan);
    }

    sealed record Parts(LoopGuard Guard, InstructionStore Store, ActionLog Log, PlanQueue Plan);
}
