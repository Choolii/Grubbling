using Grubbling.Checks;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Checks;

public sealed class RuleRunStoreTests
{
    static readonly DateTimeOffset Start = new(2026, 11, 6, 5, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task EachRule_KeepsItsNewestRunsOnly_AndOthersAreNotPushedOut()
    {
        using var folder = new TempDirectory();
        var store = new RuleRunStore(TestSettings.For(folder.Folder));
        await store.AddAsync(Run("other", Start));

        for (var index = 0; index < RuleRunStore.MaxPerInstruction + 5; index++)
        {
            await store.AddAsync(Run("chatty", Start.AddMinutes(index)));
        }

        var chatty = await store.ListAsync("chatty", 1000);
        Assert.Equal(RuleRunStore.MaxPerInstruction, chatty.Count);
        Assert.Equal(Start.AddMinutes(RuleRunStore.MaxPerInstruction + 4), chatty[0].FiredUtc);
        Assert.Equal(Start.AddMinutes(5), chatty[^1].FiredUtc);
        Assert.Single(await store.ListAsync("other", 1000));
    }

    [Fact]
    public async Task UpdateAsync_ReplacesOnlyTheRunWithThatTime()
    {
        using var folder = new TempDirectory();
        var store = new RuleRunStore(TestSettings.For(folder.Folder));
        await store.AddAsync(Run("abc12345", Start, "same"));
        await store.AddAsync(Run("abc12345", Start.AddMinutes(1), "same"));

        await store.UpdateAsync(Run("abc12345", Start.AddMinutes(1), "same") with { DryRun = true });

        var runs = await store.ListAsync("abc12345", 10);
        Assert.False(runs.Single(run => run.FiredUtc == Start).DryRun);
        Assert.True(runs.Single(run => run.FiredUtc == Start.AddMinutes(1)).DryRun);
    }

    static RuleRun Run(string instructionId, DateTimeOffset firedUtc, string? contextId = null)
    {
        return new RuleRun
        {
            InstructionId = instructionId,
            FiredUtc = firedUtc,
            ContextId = contextId ?? firedUtc.ToString("O")
        };
    }
}
