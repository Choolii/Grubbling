using Grubbling.Inventory;
using Xunit;

namespace Grubbling.Tests.Inventory;

// A big home is asked in calls of at most 60 groups. Calls follow the areas, and the groups with no area get calls of their own.
public sealed class InventoryBatchesTests
{
    [Fact]
    public void Split_MakesNoCall_ForAHomeWithNoGroups()
    {
        Assert.Empty(InventoryBatches.Split([]));
    }

    [Fact]
    public void Split_MakesOneCall_ForSixtyGroupsOrFewer()
    {
        var groups = Groups(60, area: null);

        var batches = InventoryBatches.Split(groups);

        Assert.Single(batches);
        Assert.Equal(60, batches[0].Count);
    }

    [Fact]
    public void Split_CutsGroupsWithNoAreaIntoCallsOfTheirOwn()
    {
        var batches = InventoryBatches.Split(Groups(61, area: null));

        Assert.Equal([60, 1], batches.Select(batch => batch.Count));
    }

    // Two small areas share a call while they fit, and a third one starts the next call. No area is cut in half.
    [Fact]
    public void Split_KeepsASmallAreaInOneCall()
    {
        var groups = Groups(30, "Bathroom").Concat(Groups(30, "Garage")).Concat(Groups(10, "Kitchen")).ToList();

        var batches = InventoryBatches.Split(groups);

        Assert.Equal([60, 10], batches.Select(batch => batch.Count));
        Assert.All(batches[1], group => Assert.Equal("Kitchen", group.Area));
    }

    [Fact]
    public void Split_CutsAnAreaBiggerThanACall_IntoCallsOfItsOwn()
    {
        var groups = Groups(5, "Bath").Concat(Groups(130, "Hall")).ToList();

        var batches = InventoryBatches.Split(groups);

        Assert.Equal([5, 60, 60, 10], batches.Select(batch => batch.Count));
    }

    [Fact]
    public void Split_SendsEveryGroupExactlyOnce()
    {
        var groups = Groups(70, "Hall").Concat(Groups(3, null)).Concat(Groups(20, "Kitchen")).ToList();

        var batches = InventoryBatches.Split(groups);

        var sent = batches.SelectMany(batch => batch).ToList();
        Assert.Equal(groups.Count, sent.Count);
        Assert.Equal(groups.Select(group => group.Title).Order(), sent.Select(group => group.Title).Order());
    }

    static List<FactGroup> Groups(int count, string? area)
    {
        return Enumerable.Range(0, count)
            .Select(index => new FactGroup($"{area ?? "Loose"} {index}", area, null, null, null, []))
            .ToList();
    }
}
