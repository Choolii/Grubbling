using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.HomeModel;

public sealed class HomeStoreTests
{
    [Fact]
    public async Task LoadAsync_ReturnsEmptyHome_WhenFileIsMissing()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));

        var home = await store.LoadAsync();

        Assert.Empty(home.Devices);
        Assert.Empty(home.Notes);
        Assert.Null(home.PriceSensorEntityId);
    }

    [Fact]
    public async Task Helpers_ThenLoadAsync_RoundTripEverything()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));

        await store.SaveProfileAsync(new DeviceProfile { EntityId = "switch.floor_heat", Nicknames = ["floor heat"], CanShift = true, PowerKw = 1.5m });
        await store.AddNoteAsync("Takes 2 hours to warm up", "switch.floor_heat");
        await store.SetPriceSensorAsync("sensor.nordpool_kwh_se3");

        var loaded = await store.LoadAsync();

        var device = Assert.Single(loaded.Devices);
        Assert.Equal("switch.floor_heat", device.EntityId);
        Assert.Equal(["floor heat"], device.Nicknames);
        Assert.True(device.CanShift);
        Assert.Equal(1.5m, device.PowerKw);
        Assert.Equal("Takes 2 hours to warm up", Assert.Single(loaded.Notes).Text);
        Assert.Equal("sensor.nordpool_kwh_se3", loaded.PriceSensorEntityId);
    }

    [Fact]
    public async Task Save_LeavesNoTempFileBehind()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));

        await store.AddNoteAsync("Garage door is slow", null);

        Assert.True(File.Exists(store.FilePath));
        Assert.False(File.Exists(store.FilePath + ".tmp"));
    }

    [Fact]
    public async Task SaveProfileAsync_ReplacesProfileWithSameEntityId()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));

        await store.SaveProfileAsync(new DeviceProfile { EntityId = "switch.boiler", Room = "Utility" });
        await store.SaveProfileAsync(new DeviceProfile { EntityId = "switch.boiler", Room = "Garage" });

        var home = await store.LoadAsync();
        var device = Assert.Single(home.Devices);
        Assert.Equal("Garage", device.Room);
    }

    [Fact]
    public async Task AddNoteAsync_GivesShortIdAndKeepsEntityId()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));

        var note = await store.AddNoteAsync("Car charges slowly on 10 A", "sensor.car");

        Assert.Equal(8, note.Id.Length);
        var saved = Assert.Single((await store.LoadAsync()).Notes);
        Assert.Equal(note.Id, saved.Id);
        Assert.Equal("sensor.car", saved.EntityId);
    }

    [Fact]
    public async Task AddNoteAsync_TwentyParallelCalls_AllPersist()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));

        var adds = Enumerable.Range(0, 20)
            .Select(index => store.AddNoteAsync($"note {index}", null))
            .ToList();
        await Task.WhenAll(adds);

        var notes = (await store.LoadAsync()).Notes;
        Assert.Equal(20, notes.Count);
        Assert.Equal(20, notes.Select(note => note.Id).Distinct().Count());
    }

    [Fact]
    public async Task DeleteNoteAsync_ReturnsTrue_ForExistingNote_AndFalse_ForUnknownId()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));
        var note = await store.AddNoteAsync("Garage door is slow", null);

        var deleted = await store.DeleteNoteAsync(note.Id);
        var deletedAgain = await store.DeleteNoteAsync(note.Id);

        Assert.True(deleted);
        Assert.False(deletedAgain);
        Assert.Empty((await store.LoadAsync()).Notes);
    }

    [Fact]
    public async Task LoadAsync_Throws_NamingFile_WhenFileIsCorrupt()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));
        Directory.CreateDirectory(folder.Folder);
        await File.WriteAllTextAsync(store.FilePath, "{not json");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => store.LoadAsync());

        Assert.Contains(store.FilePath, error.Message);
    }

    [Fact]
    public async Task AddNoteAsync_DoesNotOverwrite_WhenFileIsCorrupt()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));
        Directory.CreateDirectory(folder.Folder);
        await File.WriteAllTextAsync(store.FilePath, "{not json");

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.AddNoteAsync("new note", null));

        // The broken file is left as it was, so the user can still look at it and fix it.
        Assert.Equal("{not json", await File.ReadAllTextAsync(store.FilePath));
    }

    [Fact]
    public async Task SetPriceSensorAsync_SavesEntityId()
    {
        using var folder = new TempDirectory();
        var store = new HomeStore(TestSettings.For(folder.Folder));

        await store.SetPriceSensorAsync("sensor.nordpool_kwh_se3");

        var home = await store.LoadAsync();
        Assert.Equal("sensor.nordpool_kwh_se3", home.PriceSensorEntityId);
    }
}
