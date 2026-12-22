using Grubbling.Inventory;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Inventory;

// A run that was going when the app stopped must not show as running for ever.
public sealed class InventoryStoreTests
{
    [Fact]
    public async Task FailStaleRunAsync_MarksARunningRunFailed_WithAPlainReason()
    {
        using var folder = new TempDirectory();
        var store = new InventoryStore(TestSettings.For(folder.Folder));
        await store.SaveAsync(new InventoryRun { Status = InventoryStatus.Running, Progress = new InventoryProgress() });

        await store.FailStaleRunAsync();
        var run = await store.LoadAsync();

        Assert.Equal(InventoryStatus.Failed, run!.Status);
        Assert.Equal(InventoryStore.StoppedText, run.Problem);
        Assert.Null(run.Progress);
    }

    [Fact]
    public async Task FailStaleRunAsync_LeavesADoneRunAlone()
    {
        using var folder = new TempDirectory();
        var store = new InventoryStore(TestSettings.For(folder.Folder));
        await store.SaveAsync(new InventoryRun { Status = InventoryStatus.Done });

        await store.FailStaleRunAsync();

        Assert.Equal(InventoryStatus.Done, (await store.LoadAsync())!.Status);
    }

    [Fact]
    public async Task FailStaleRunAsync_DoesNothing_WhenThereIsNoRun()
    {
        using var folder = new TempDirectory();
        var store = new InventoryStore(TestSettings.For(folder.Folder));

        await store.FailStaleRunAsync();

        Assert.Null(await store.LoadAsync());
    }
}
