using Grubbling.DayPlans;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The lowerings' checks, kept for 30 days and no longer.
public sealed class AdjustmentCheckStoreTests
{
    static readonly DateTimeOffset First = PlannerRig.Utc(6, 11);

    [Fact]
    public async Task AddAsync_KeepsThirtyDays_AndDropsTheOlderOnesOnSave()
    {
        using var folder = new TempDirectory();
        var store = new AdjustmentCheckStore(TestSettings.For(folder.Folder));
        await store.AddAsync(Check(First));

        // Exactly thirty days after the first check, the first is still kept.
        await store.AddAsync(Check(First.AddDays(30)));
        Assert.Equal([First, First.AddDays(30)], (await store.LoadAllAsync()).Select(check => check.EndedUtc));

        // One minute later, the first is more than thirty days older than the newest, so it goes.
        await store.AddAsync(Check(First.AddDays(30).AddMinutes(1)));
        Assert.Equal([First.AddDays(30), First.AddDays(30).AddMinutes(1)], (await store.LoadAllAsync()).Select(check => check.EndedUtc));
    }

    [Fact]
    public async Task AChecksHoldsItsFields_AfterAReload()
    {
        using var folder = new TempDirectory();
        await new AdjustmentCheckStore(TestSettings.For(folder.Folder)).AddAsync(Check(First));

        var loaded = Assert.Single(await new AdjustmentCheckStore(TestSettings.For(folder.Folder)).LoadAllAsync());

        Assert.Equal("abc12345", loaded.InstructionId);
        Assert.Equal("climate.heat_pump", loaded.EntityId);
        Assert.Equal(AdjustmentHow.Restored, loaded.How);
        Assert.Equal(18m, loaded.AppliedValue);
    }

    static AdjustmentCheck Check(DateTimeOffset endedUtc)
    {
        return new AdjustmentCheck
        {
            InstructionId = "abc12345",
            EntityId = "climate.heat_pump",
            StepStartUtc = endedUtc.AddHours(-1),
            PlannedEndUtc = endedUtc,
            EndedUtc = endedUtc,
            AppliedValue = 18m,
            ReturnValue = 20m,
            How = AdjustmentHow.Restored
        };
    }
}
