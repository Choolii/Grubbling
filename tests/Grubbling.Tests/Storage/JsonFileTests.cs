using Grubbling.Storage;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Storage;

public sealed class JsonFileTests
{
    public sealed class Sample
    {
        public List<string> Items { get; set; } = [];
    }

    [Fact]
    public async Task LoadAsync_ReturnsNewValue_WhenFileIsMissing()
    {
        using var folder = new TempDirectory();
        var file = new JsonFile<Sample>(Path.Combine(folder.Folder, "sample.json"));

        var sample = await file.LoadAsync();

        Assert.Empty(sample.Items);
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTrips()
    {
        using var folder = new TempDirectory();
        var file = new JsonFile<Sample>(Path.Combine(folder.Folder, "sample.json"));

        await file.SaveAsync(new Sample { Items = ["first", "second"] });
        var loaded = await file.LoadAsync();

        Assert.Equal(["first", "second"], loaded.Items);
    }

    [Fact]
    public async Task SaveAsync_LeavesNoTempFileBehind()
    {
        using var folder = new TempDirectory();
        var file = new JsonFile<Sample>(Path.Combine(folder.Folder, "sample.json"));

        await file.SaveAsync(new Sample());

        Assert.True(File.Exists(file.FilePath));
        Assert.False(File.Exists(file.FilePath + ".tmp"));
    }

    [Fact]
    public async Task LoadAsync_ThrowsNamingPath_WhenFileIsCorrupt()
    {
        using var folder = new TempDirectory();
        var file = new JsonFile<Sample>(Path.Combine(folder.Folder, "sample.json"));
        Directory.CreateDirectory(folder.Folder);
        await File.WriteAllTextAsync(file.FilePath, "{not json");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => file.LoadAsync());

        Assert.Contains(file.FilePath, error.Message);
    }

    [Fact]
    public async Task ChangeAsync_KeepsFile_WhenChangeThrows()
    {
        using var folder = new TempDirectory();
        var file = new JsonFile<Sample>(Path.Combine(folder.Folder, "sample.json"));
        await file.SaveAsync(new Sample { Items = ["kept"] });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => file.ChangeAsync(_ => throw new InvalidOperationException("change refused")));

        var loaded = await file.LoadAsync();
        Assert.Equal(["kept"], loaded.Items);
    }

    [Fact]
    public async Task ChangeAsync_TwentyParallelCalls_AllApplied()
    {
        using var folder = new TempDirectory();
        var file = new JsonFile<Sample>(Path.Combine(folder.Folder, "sample.json"));

        var changes = Enumerable.Range(0, 20)
            .Select(index => file.ChangeAsync(data => data.Items.Add($"item {index}")))
            .ToList();
        await Task.WhenAll(changes);

        var loaded = await file.LoadAsync();
        Assert.Equal(20, loaded.Items.Distinct().Count());
    }
}
