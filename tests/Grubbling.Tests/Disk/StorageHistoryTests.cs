using Grubbling.Disk;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Disk;

// The daily readings of the disk, saved to storage-history.json. One reading per day, and only the last 90 days are kept.
public sealed class StorageHistoryTests
{
    static readonly DateOnly Today = new(2026, 12, 5);

    [Fact]
    public async Task ANewReadingForTheSameDay_ReplacesTheOldOne()
    {
        using var folder = new TempDirectory();
        var history = new StorageHistory(TestSettings.For(folder.Folder));

        await history.SaveDayAsync(new StorageReading(Today, 50, 20, 100, null));
        await history.SaveDayAsync(new StorageReading(Today, 61, 18, 120, 7));

        var readings = await history.ListAsync();
        var only = Assert.Single(readings);
        Assert.Equal(61, only.UsedPercent);
        Assert.Equal(120, only.RecorderPerDay);
        Assert.Equal(7, only.InfluxPerDay);
    }

    [Fact]
    public async Task KeepsTheLastNinetyDays_AndDropsTheRest()
    {
        using var folder = new TempDirectory();
        var history = new StorageHistory(TestSettings.For(folder.Folder));

        // Saved oldest first, so the cut happens as the newest day comes in.
        for (var back = 100; back >= 0; back--)
        {
            await history.SaveDayAsync(new StorageReading(Today.AddDays(-back), 50, 20, 100, null));
        }

        var readings = await history.ListAsync();
        Assert.Equal(StorageHistory.KeepDays, readings.Count);
        Assert.Equal(Today.AddDays(-89), readings[0].Date);
        Assert.Equal(Today, readings[^1].Date);
    }

    [Fact]
    public async Task ListsTheReadingsOldestFirst()
    {
        using var folder = new TempDirectory();
        var history = new StorageHistory(TestSettings.For(folder.Folder));

        await history.SaveDayAsync(new StorageReading(Today, 50, 20, 100, null));
        await history.SaveDayAsync(new StorageReading(Today.AddDays(-1), 49, 21, 90, null));

        var readings = await history.ListAsync();
        Assert.Equal([Today.AddDays(-1), Today], readings.Select(reading => reading.Date));
    }

    [Fact]
    public async Task HasDay_IsTrueOnlyForASavedDay()
    {
        using var folder = new TempDirectory();
        var history = new StorageHistory(TestSettings.For(folder.Folder));

        await history.SaveDayAsync(new StorageReading(Today, 50, 20, 100, null));

        Assert.True(await history.HasDayAsync(Today));
        Assert.False(await history.HasDayAsync(Today.AddDays(1)));
    }
}
