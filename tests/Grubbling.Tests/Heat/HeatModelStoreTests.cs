using Grubbling.Heat;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Heat;

// The store keeps the newest model of each building, matches names without case, and keeps at most six buildings.
public sealed class HeatModelStoreTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 3, 2, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task NoFile_ReadsAsNoModels()
    {
        using var folder = new TempDirectory();
        var store = new HeatModelStore(TestSettings.For(folder.Folder));

        Assert.Empty(await store.LoadAsync());
    }

    [Fact]
    public async Task Save_ReplacesTheSameBuilding_AndAddsAnother()
    {
        using var folder = new TempDirectory();
        var store = new HeatModelStore(TestSettings.For(folder.Folder));

        await store.SaveAsync(Model("House", "First."));
        await store.SaveAsync(Model("Cabin", "Small."));
        await store.SaveAsync(Model("house", "Second."));

        var models = await store.LoadAsync();
        Assert.Equal(["house", "Cabin"], models.Select(model => model.Building));
        Assert.Equal("Second.", models[0].Text);
    }

    [Fact]
    public async Task Save_RefusesANewBuilding_WhenSixAreKept()
    {
        using var folder = new TempDirectory();
        var store = new HeatModelStore(TestSettings.For(folder.Folder));
        for (var index = 1; index <= HeatModelStore.MaxBuildings; index++)
        {
            Assert.True(await store.SaveAsync(Model($"Building {index}", "Text.")));
        }

        Assert.False(await store.SaveAsync(Model("One more", "Text.")));
        Assert.True(await store.SaveAsync(Model("Building 1", "New text.")));
        Assert.Equal(HeatModelStore.MaxBuildings, (await store.LoadAsync()).Count);
    }

    [Fact]
    public async Task Remove_TakesTheBuildingAway()
    {
        using var folder = new TempDirectory();
        var store = new HeatModelStore(TestSettings.For(folder.Folder));
        await store.SaveAsync(Model("House", "Text."));

        Assert.True(await store.RemoveAsync("HOUSE"));
        Assert.False(await store.RemoveAsync("House"));
        Assert.Empty(await store.LoadAsync());
    }

    static HeatModel Model(string building, string text)
    {
        return new HeatModel { Building = building, Text = text, AgentName = "Heat model", WrittenUtc = Now };
    }
}
