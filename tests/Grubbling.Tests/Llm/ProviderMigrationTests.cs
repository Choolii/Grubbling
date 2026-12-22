using System.Text.Json;
using Grubbling.Llm;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Llm;

public sealed class ProviderMigrationTests
{
    // A providers.json as the previous version wrote it: one model on each provider, and a defaultId.
    const string OldFile = """
        {
          "providers": [
            {
              "id": "a1b2c3d4",
              "name": "OpenAI",
              "baseUrl": "https://api.openai.test/v1",
              "model": "gpt-old",
              "apiKey": "old-key",
              "temperature": 0.4,
              "timeoutSeconds": 90
            },
            {
              "id": "e5f6a7b8",
              "name": "Ollama",
              "baseUrl": "http://ollama.test:11434/v1",
              "model": "llama-old",
              "timeoutSeconds": 300
            }
          ],
          "defaultId": "e5f6a7b8"
        }
        """;

    [Fact]
    public async Task OldFile_KeepsEachProvidersId_AndMakesOneModelWithTheSameId()
    {
        using var folder = new TempDirectory();
        WriteFile(folder, OldFile);
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        var data = await store.LoadAsync();

        Assert.Equal(2, data.Providers.Count);
        Assert.Equal("a1b2c3d4", data.Providers[0].Id);
        Assert.Equal("old-key", data.Providers[0].ApiKey);
        Assert.Equal(90, data.Providers[0].TimeoutSeconds);
        Assert.Equal(300, data.Providers[1].TimeoutSeconds);

        Assert.Equal(2, data.Models.Count);
        var openAi = data.Models.Single(model => model.Id == "a1b2c3d4");
        Assert.Equal("a1b2c3d4", openAi.ProviderId);
        Assert.Equal("gpt-old", openAi.Model);
        Assert.Equal(0.4, openAi.Temperature);

        var ollama = data.Models.Single(model => model.Id == "e5f6a7b8");
        Assert.Equal("e5f6a7b8", ollama.ProviderId);
        Assert.Equal("llama-old", ollama.Model);
        Assert.Null(ollama.Temperature);
    }

    [Fact]
    public async Task OldFile_TurnsTheOldDefaultIntoTheDraftingJob()
    {
        using var folder = new TempDirectory();
        WriteFile(folder, OldFile);
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        var jobs = (await store.LoadAsync()).Jobs;

        Assert.Equal("e5f6a7b8", jobs.DraftModelId);
        Assert.Null(jobs.LearnModelId);
    }

    [Fact]
    public async Task OldFile_IsWrittenBackInTheNewShape()
    {
        using var folder = new TempDirectory();
        WriteFile(folder, OldFile);
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        await store.LoadAsync();

        using var saved = JsonDocument.Parse(File.ReadAllText(FilePath(folder)));
        var root = saved.RootElement;
        Assert.False(root.TryGetProperty("defaultId", out _));
        Assert.Equal(2, root.GetProperty("models").GetArrayLength());

        // The provider no longer carries a model or a temperature. Those now belong to the model.
        var firstProvider = root.GetProperty("providers")[0];
        Assert.False(firstProvider.TryGetProperty("model", out _));
        Assert.False(firstProvider.TryGetProperty("temperature", out _));
        Assert.Equal("old-key", firstProvider.GetProperty("apiKey").GetString());
    }

    [Fact]
    public async Task OldInstructionProviderId_StillResolvesToAWorkingModel()
    {
        // Instructions drafted before models existed keep the provider id. That id is now the id of its model.
        using var folder = new TempDirectory();
        WriteFile(folder, OldFile);
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        var resolved = await store.ResolveAsync("a1b2c3d4");

        Assert.Equal("gpt-old", resolved!.Model);
        Assert.Equal("OpenAI", resolved.ProviderName);
        Assert.Equal("https://api.openai.test/v1", resolved.BaseUrl);
        Assert.Equal("old-key", resolved.ApiKey);
    }

    [Fact]
    public async Task OldFile_WithAGoneDefault_DraftsWithTheFirstModel()
    {
        using var folder = new TempDirectory();
        WriteFile(folder, OldFile.Replace("\"defaultId\": \"e5f6a7b8\"", "\"defaultId\": \"gone1234\""));
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        var jobs = (await store.LoadAsync()).Jobs;

        Assert.Equal("a1b2c3d4", jobs.DraftModelId);
    }

    [Fact]
    public async Task OldFile_ChangedThroughTheStore_IsMigratedFirst_ThenTheChangeIsAdded()
    {
        // A change must not be added to the old fields. The file is converted first, then the new model is added.
        using var folder = new TempDirectory();
        WriteFile(folder, OldFile);
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        await store.AddModelAsync("a1b2c3d4", new ModelForm("gpt-new", null, "low", null));

        var data = await store.LoadAsync();
        Assert.Equal(3, data.Models.Count);
        Assert.Equal("e5f6a7b8", data.Jobs.DraftModelId);
        Assert.Equal("gpt-old", data.Models.Single(model => model.Id == "a1b2c3d4").Model);
    }

    static void WriteFile(TempDirectory folder, string text)
    {
        Directory.CreateDirectory(folder.Folder);
        File.WriteAllText(FilePath(folder), text);
    }

    static string FilePath(TempDirectory folder)
    {
        return Path.Combine(folder.Folder, "providers.json");
    }
}
