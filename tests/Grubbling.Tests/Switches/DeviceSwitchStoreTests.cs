using Grubbling.Storage;
using Grubbling.Switches;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Switches;

// The switches are kept for two weeks and never more than the cap, so the file stays small.
public sealed class DeviceSwitchStoreTests
{
    static readonly DateTimeOffset Start = new(2026, 11, 6, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AddAsync_KeepsWhatItWritesAndReadsItBack()
    {
        using var folder = new TempDirectory();
        var store = new DeviceSwitchStore(TestSettings.For(folder.Folder));

        await store.AddAsync(Item(Start, "on"));

        var item = Assert.Single(await store.AllAsync());
        Assert.Equal("on", item.State);
        Assert.Equal(Start, item.TimeUtc);
    }

    [Fact]
    public async Task AddAsync_DropsItemsOlderThanTwoWeeks()
    {
        using var folder = new TempDirectory();
        var store = new DeviceSwitchStore(TestSettings.For(folder.Folder));

        await store.AddAsync(Item(Start, "on"));
        await store.AddAsync(Item(Start.AddDays(15), "off"));

        Assert.Equal(["off"], (await store.AllAsync()).Select(item => item.State));
    }

    [Fact]
    public async Task AddAsync_KeepsItemsExactlyTwoWeeksOld()
    {
        using var folder = new TempDirectory();
        var store = new DeviceSwitchStore(TestSettings.For(folder.Folder));

        await store.AddAsync(Item(Start, "on"));
        await store.AddAsync(Item(Start.AddDays(14), "off"));

        Assert.Equal(2, (await store.AllAsync()).Count);
    }

    [Fact]
    public async Task AddAsync_NeverKeepsMoreThanTheCap_AndDropsTheOldest()
    {
        using var folder = new TempDirectory();
        var settings = TestSettings.For(folder.Folder);

        // The file is written in one go with a full cap, so the test does not have to add thousands of items one by one.
        var full = Enumerable.Range(0, DeviceSwitchStore.MaxEntries)
            .Select(index => Item(Start.AddMinutes(index), index.ToString()))
            .ToList();
        await new JsonFile<List<DeviceSwitch>>(Path.Combine(settings.DataDirectory, "device-switches.json")).SaveAsync(full);

        var newest = Item(Start.AddMinutes(DeviceSwitchStore.MaxEntries), "newest");
        await new DeviceSwitchStore(settings).AddAsync(newest);

        var kept = await new DeviceSwitchStore(settings).AllAsync();
        Assert.Equal(DeviceSwitchStore.MaxEntries, kept.Count);
        Assert.Equal("newest", kept[^1].State);
        Assert.Equal("1", kept[0].State);
    }

    static DeviceSwitch Item(DateTimeOffset time, string state)
    {
        return new DeviceSwitch
        {
            TimeUtc = time,
            EntityId = "switch.floor_heat",
            State = state,
            Cause = new SwitchCause(SwitchCauseKinds.Device, null, null)
        };
    }
}
