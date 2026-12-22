using Grubbling.DayPlans;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The day plan's file, read back. An old dayplan.json was written before periods existed, and it must still load.
public sealed class DayPlanStoreTests
{
    [Fact]
    public async Task AnOldDayPlanFile_WithoutPeriods_StillLoads_WithNoPeriods()
    {
        using var folder = new TempDirectory();
        Directory.CreateDirectory(folder.Folder);
        var old = """
            {"plan":{"day":"2026-11-06","madeAtUtc":"2026-11-06T10:00:00+00:00","trigger":"First plan",
            "outlook":"A flat day.","steps":[],"struck":[],"watch":[],"fromAi":true,"modelName":"Test AI",
            "priceFingerprint":"prices","adjustmentsKey":"abc12345:1"}}
            """;
        await File.WriteAllTextAsync(Path.Combine(folder.Folder, "dayplan.json"), old);
        var store = new DayPlanStore(TestSettings.For(folder.Folder));

        var plan = await store.LoadAsync();

        Assert.NotNull(plan);
        Assert.Equal("A flat day.", plan.Outlook);
        Assert.Empty(plan.Periods);
    }

    [Fact]
    public async Task APlanWithPeriods_IsReadBack_WithThem()
    {
        using var folder = new TempDirectory();
        var store = new DayPlanStore(TestSettings.For(folder.Folder));
        var period = new DayPlanPeriod(PlannerRig.Utc(6, 6), PlannerRig.Utc(6, 8), DayPlanKinds.Expensive);
        var plan = new DayPlan(
            Day: new DateOnly(2026, 11, 6),
            MadeAtUtc: PlannerRig.NowUtc,
            Trigger: "First plan",
            Outlook: "Expensive morning.",
            Steps: [],
            Struck: [],
            Watch: [],
            FromAi: true,
            ModelName: null,
            PriceFingerprint: "prices",
            AdjustmentsKey: "abc12345:1")
        {
            Periods = [period]
        };

        await store.SaveAsync(plan);
        var loaded = await new DayPlanStore(TestSettings.For(folder.Folder)).LoadAsync();

        Assert.Equal([period], loaded!.Periods);
    }
}
