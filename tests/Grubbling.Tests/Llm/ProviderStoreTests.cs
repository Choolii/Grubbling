using Grubbling.Llm;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Llm;

public sealed class ProviderStoreTests
{
    const string BaseUrl = "https://llm.test/v1";

    [Fact]
    public async Task AddAsync_DefaultsTheTimeoutTo120Seconds_WhenNoneIsSent()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        var added = await store.AddAsync(FormNamed("First"));

        Assert.Equal(120, added.TimeoutSeconds);
    }

    [Fact]
    public async Task AddAsync_MakesAProviderWithoutModels()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        await store.AddAsync(FormNamed("First"));

        var data = await store.LoadAsync();
        Assert.Single(data.Providers);
        Assert.Empty(data.Models);
        Assert.Null(data.Jobs.DraftModelId);
    }

    [Fact]
    public async Task UpdateAsync_ChangesTheFieldsAndKeepsTheId()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var added = await store.AddAsync(FormNamed("First"));

        var updated = await store.UpdateAsync(added.Id, new ProviderForm("Renamed", BaseUrl, null, 300));

        Assert.Equal(added.Id, updated.Id);
        Assert.Equal("Renamed", updated.Name);
        Assert.Equal(300, updated.TimeoutSeconds);
    }

    [Fact]
    public async Task UpdateAsync_Throws_NotFound_ForUnknownId()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        await Assert.ThrowsAsync<ProviderNotFoundException>(() => store.UpdateAsync("missing1", FormNamed("Any")));
    }

    [Fact]
    public async Task UpdateAsync_ChangingBaseUrl_ClearsTheSavedKey()
    {
        // A key saved for one server must not go to another server because the address was edited.
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var added = await store.AddAsync(new ProviderForm("Saved", "https://first.test/v1", "saved-key", null));

        var updated = await store.UpdateAsync(added.Id, new ProviderForm("Saved", "https://second.test/v1", null, null));

        Assert.Null(updated.ApiKey);
        Assert.Null((await store.GetAsync(added.Id))!.ApiKey);
    }

    [Fact]
    public async Task UpdateAsync_ChangingBaseUrl_KeepsANewKeyTheSameSaveSets()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var added = await store.AddAsync(new ProviderForm("Saved", "https://first.test/v1", "saved-key", null));

        var updated = await store.UpdateAsync(added.Id, new ProviderForm("Saved", "https://second.test/v1", "new-key", null));

        Assert.Equal("new-key", updated.ApiKey);
    }

    [Fact]
    public async Task UpdateAsync_NullKey_KeepsTheSavedKey_WhenAddressIsTheSame()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var added = await store.AddAsync(new ProviderForm("Saved", BaseUrl, "saved-key", null));

        var updated = await store.UpdateAsync(added.Id, new ProviderForm("Renamed", BaseUrl, null, null));

        Assert.Equal("saved-key", updated.ApiKey);
    }

    [Fact]
    public async Task UpdateAsync_EmptyKey_RemovesTheSavedKey()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var added = await store.AddAsync(new ProviderForm("Saved", BaseUrl, "saved-key", null));

        var updated = await store.UpdateAsync(added.Id, new ProviderForm("Saved", BaseUrl, string.Empty, null));

        Assert.Null(updated.ApiKey);
    }

    [Fact]
    public async Task UpdateAsync_NewKey_ReplacesTheSavedKey()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var added = await store.AddAsync(new ProviderForm("Saved", BaseUrl, "saved-key", null));

        var updated = await store.UpdateAsync(added.Id, new ProviderForm("Saved", BaseUrl, "new-key", null));

        Assert.Equal("new-key", updated.ApiKey);
    }

    [Theory]
    [InlineData(null, BaseUrl, null, null)]
    [InlineData("", BaseUrl, null, null)]
    [InlineData("Name", null, null, null)]
    [InlineData("Name", "localhost:11434/v1", null, null)]
    [InlineData("Name", "ftp://llm.test/v1", null, null)]
    [InlineData("Name", BaseUrl, null, 4)]
    [InlineData("Name", BaseUrl, null, 601)]
    public async Task AddAsync_Throws_WhenTheFormIsNotValid(string? name, string? baseUrl, string? apiKey, int? timeoutSeconds)
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var form = new ProviderForm(name, baseUrl, apiKey, timeoutSeconds);

        await Assert.ThrowsAsync<ProviderInputException>(() => store.AddAsync(form));
    }

    [Fact]
    public async Task UpdateAsync_Throws_WhenTheFormIsNotValid_AndChangesNothing()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var added = await store.AddAsync(FormNamed("Keep me"));

        await Assert.ThrowsAsync<ProviderInputException>(
            () => store.UpdateAsync(added.Id, new ProviderForm("", BaseUrl, null, null)));

        Assert.Equal("Keep me", (await store.GetAsync(added.Id))!.Name);
    }

    [Fact]
    public async Task DeleteAsync_Throws_NotFound_ForUnknownId()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        await Assert.ThrowsAsync<ProviderNotFoundException>(() => store.DeleteAsync("missing1"));
    }

    [Fact]
    public async Task DeleteAsync_RemovesTheProvidersModels_AndKeepsTheOthers()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var first = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var second = await store.AddProviderWithModelAsync("Second", BaseUrl, "second-model");

        await store.DeleteAsync(first.ProviderId);

        var data = await store.LoadAsync();
        Assert.Single(data.Providers);
        Assert.Single(data.Models);
        Assert.Equal(second.Id, data.Models[0].Id);
    }

    [Fact]
    public async Task DeleteAsync_OfTheDraftingModelsProvider_HandsDraftingToTheFirstModelLeft()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var other = await store.AddProviderWithModelAsync("Second", BaseUrl, "second-model");

        await store.DeleteAsync(draft.ProviderId);

        Assert.Equal(other.Id, (await store.LoadAsync()).Jobs.DraftModelId);
    }

    [Fact]
    public async Task SeedFromSettingsAsync_CreatesOneProviderAndOneModel_WhenNoFileExists()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        await store.SeedFromSettingsAsync();

        var data = await store.LoadAsync();
        Assert.Single(data.Providers);
        Assert.Single(data.Models);
        var draft = await store.GetForJobAsync(AiJob.Draft);
        Assert.Equal("From configuration", draft!.ProviderName);
        Assert.Equal("http://llm.test/v1", draft.BaseUrl);
        Assert.Equal("test-model", draft.Model);
        Assert.Equal("llm-test-key", draft.ApiKey);
    }

    [Fact]
    public async Task SeedFromSettingsAsync_CreatesNothing_WhenModelIsBlank()
    {
        using var folder = new TempDirectory();
        var settings = TestSettings.For(folder.Folder);
        settings.LlmModel = string.Empty;
        var store = new ProviderStore(settings);

        await store.SeedFromSettingsAsync();

        Assert.Empty((await store.LoadAsync()).Providers);
    }

    [Fact]
    public async Task SeedFromSettingsAsync_DoesNotSeedAgain_AfterTheUserDeletedTheProvider()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        await store.SeedFromSettingsAsync();
        var seeded = (await store.LoadAsync()).Providers.Single();
        await store.DeleteAsync(seeded.Id);

        await store.SeedFromSettingsAsync();

        Assert.Empty((await store.LoadAsync()).Providers);
    }

    [Fact]
    public async Task AddModelAsync_FirstModel_BecomesTheDraftModel()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var provider = await store.AddAsync(FormNamed("Only"));

        var model = await store.AddModelAsync(provider.Id, new ModelForm("first-model", null, null, null));

        Assert.Equal(model.Id, (await store.LoadAsync()).Jobs.DraftModelId);
    }

    [Fact]
    public async Task AddModelAsync_LaterModel_KeepsTheDraftModel()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var first = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");

        await store.AddProviderWithModelAsync("Second", BaseUrl, "second-model");

        Assert.Equal(first.Id, (await store.LoadAsync()).Jobs.DraftModelId);
    }

    [Fact]
    public async Task AddModelAsync_Throws_NotFound_ForUnknownProvider()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        await Assert.ThrowsAsync<ProviderNotFoundException>(
            () => store.AddModelAsync("missing1", new ModelForm("model", null, null, null)));
    }

    [Fact]
    public async Task UpdateModelAsync_ChangesTheSettings_AndKeepsTheId()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var model = await store.AddProviderWithModelAsync("Only", BaseUrl, "first-model");

        var updated = await store.UpdateModelAsync(model.Id, new ModelForm("second-model", 0.3, "high", "flex"));

        Assert.Equal(model.Id, updated.Id);
        Assert.Equal("second-model", updated.Model);
        Assert.Equal(0.3, updated.Temperature);
        Assert.Equal("high", updated.ReasoningEffort);
        Assert.Equal("flex", updated.Speed);
    }

    [Fact]
    public async Task UpdateModelAsync_NullSettings_ClearTheSavedOnes()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var provider = await store.AddAsync(FormNamed("Only"));
        var model = await store.AddModelAsync(provider.Id, new ModelForm("model", 0.5, "low", "priority"));

        var updated = await store.UpdateModelAsync(model.Id, new ModelForm("model", null, null, null));

        Assert.Null(updated.Temperature);
        Assert.Null(updated.ReasoningEffort);
        Assert.Null(updated.Speed);
    }

    [Fact]
    public async Task UpdateModelAsync_Throws_NotFound_ForUnknownId()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        await Assert.ThrowsAsync<ModelNotFoundException>(
            () => store.UpdateModelAsync("missing1", new ModelForm("model", null, null, null)));
    }

    [Fact]
    public async Task DeleteModelAsync_DraftModel_HandsDraftingToTheFirstModelLeft()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var second = await store.AddProviderWithModelAsync("Second", BaseUrl, "second-model");
        await store.AddProviderWithModelAsync("Third", BaseUrl, "third-model");

        await store.DeleteModelAsync(draft.Id);

        Assert.Equal(second.Id, (await store.LoadAsync()).Jobs.DraftModelId);
    }

    [Fact]
    public async Task DeleteModelAsync_OnlyModel_LeavesNoDraftModel()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var only = await store.AddProviderWithModelAsync("Only", BaseUrl, "only-model");

        await store.DeleteModelAsync(only.Id);

        Assert.Null((await store.LoadAsync()).Jobs.DraftModelId);
        Assert.Null(await store.GetForJobAsync(AiJob.Draft));
    }

    [Fact]
    public async Task DeleteModelAsync_LearningModel_SetsLearningBackToSameAsDrafting()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var learning = await store.AddProviderWithModelAsync("Second", BaseUrl, "second-model");
        await store.SetJobsAsync(draft.Id, learning.Id);

        await store.DeleteModelAsync(learning.Id);

        var jobs = (await store.LoadAsync()).Jobs;
        Assert.Equal(draft.Id, jobs.DraftModelId);
        Assert.Null(jobs.LearnModelId);
    }

    [Fact]
    public async Task DeleteModelAsync_Throws_NotFound_ForUnknownId()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        await Assert.ThrowsAsync<ModelNotFoundException>(() => store.DeleteModelAsync("missing1"));
    }

    [Fact]
    public async Task SetJobsAsync_SetsBothJobs()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var learning = await store.AddProviderWithModelAsync("Second", BaseUrl, "second-model");

        await store.SetJobsAsync(draft.Id, learning.Id);

        var jobs = (await store.LoadAsync()).Jobs;
        Assert.Equal(draft.Id, jobs.DraftModelId);
        Assert.Equal(learning.Id, jobs.LearnModelId);
    }

    [Theory]
    [InlineData("missing1", null)]
    [InlineData(null, "missing1")]
    public async Task SetJobsAsync_Refuses_AnUnknownId_AndChangesNothing(string? draftId, string? learnId)
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");

        await Assert.ThrowsAsync<ProviderInputException>(() => store.SetJobsAsync(draftId ?? draft.Id, learnId));

        Assert.Equal(draft.Id, (await store.LoadAsync()).Jobs.DraftModelId);
        Assert.Null((await store.LoadAsync()).Jobs.LearnModelId);
    }

    [Fact]
    public async Task GetForJobAsync_Review_FallsBackToDrafting_WhenNoReviewModelIsSet()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");

        var review = await store.GetForJobAsync(AiJob.Review);

        Assert.Equal(draft.Id, review!.Id);
    }

    [Fact]
    public async Task GetForJobAsync_Review_UsesItsOwnModel_WhenOneIsSet()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var reviewing = await store.AddProviderWithModelAsync("Second", BaseUrl, "review-model");
        await store.SetJobsAsync(draft.Id, null, reviewing.Id);

        var review = await store.GetForJobAsync(AiJob.Review);
        var drafted = await store.GetForJobAsync(AiJob.Draft);

        Assert.Equal("review-model", review!.Model);
        Assert.Equal("first-model", drafted!.Model);
    }

    [Fact]
    public async Task SetJobsAsync_Refuses_AnUnknownReviewModel_AndChangesNothing()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");

        await Assert.ThrowsAsync<ProviderInputException>(() => store.SetJobsAsync(draft.Id, null, "missing1"));

        Assert.Null((await store.LoadAsync()).Jobs.ReviewModelId);
    }

    [Fact]
    public async Task DeleteModelAsync_ReviewModel_SetsReviewBackToSameAsDrafting()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var reviewing = await store.AddProviderWithModelAsync("Second", BaseUrl, "review-model");
        await store.SetJobsAsync(draft.Id, null, reviewing.Id);

        await store.DeleteModelAsync(reviewing.Id);

        var jobs = (await store.LoadAsync()).Jobs;
        Assert.Equal(draft.Id, jobs.DraftModelId);
        Assert.Null(jobs.ReviewModelId);
    }

    [Fact]
    public async Task GetForJobAsync_Learning_FallsBackToDrafting_WhenNoLearningModelIsSet()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");

        var learn = await store.GetForJobAsync(AiJob.Learn);

        Assert.Equal(draft.Id, learn!.Id);
        Assert.Equal("first-model", learn.Model);
    }

    [Fact]
    public async Task GetForJobAsync_Learning_UsesItsOwnModel_WhenOneIsSet()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var learning = await store.AddProviderWithModelAsync("Second", BaseUrl, "second-model");
        await store.SetJobsAsync(draft.Id, learning.Id);

        var learn = await store.GetForJobAsync(AiJob.Learn);
        var drafted = await store.GetForJobAsync(AiJob.Draft);

        Assert.Equal("second-model", learn!.Model);
        Assert.Equal("first-model", drafted!.Model);
    }

    [Fact]
    public async Task GetForJobAsync_IsNull_WhenNoModelExists()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        Assert.Null(await store.GetForJobAsync(AiJob.Draft));
        Assert.Null(await store.GetForJobAsync(AiJob.Learn));
    }

    [Fact]
    public async Task ResolveAsync_GivesTheProvidersConnection_WithTheModelsSettings()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var provider = await store.AddAsync(new ProviderForm("Saved", BaseUrl, "saved-key", 90));
        var model = await store.AddModelAsync(provider.Id, new ModelForm("gpt-test", 0.2, "medium", "priority"));

        var resolved = await store.ResolveAsync(model.Id);

        Assert.Equal(model.Id, resolved!.Id);
        Assert.Equal("Saved", resolved.ProviderName);
        Assert.Equal(BaseUrl, resolved.BaseUrl);
        Assert.Equal("saved-key", resolved.ApiKey);
        Assert.Equal(90, resolved.TimeoutSeconds);
        Assert.Equal("gpt-test", resolved.Model);
        Assert.Equal(0.2, resolved.Temperature);
        Assert.Equal("medium", resolved.ReasoningEffort);
        Assert.Equal("priority", resolved.Speed);
    }

    [Fact]
    public async Task ResolveAsync_IsNull_ForUnknownId()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));

        Assert.Null(await store.ResolveAsync("missing1"));
    }

    [Fact]
    public void ResolvedModel_ToString_DoesNotShowTheKey()
    {
        // A log line or a debugger that prints the model must not show the key.
        var resolved = new ResolvedModel("id1", "Saved", BaseUrl, "secret-key-value", 120, "model", null, null, null);

        Assert.DoesNotContain("secret-key-value", resolved.ToString());
        Assert.Contains(BaseUrl, resolved.ToString());
    }

    [Fact]
    public void ProviderForm_ToString_DoesNotShowTheKey()
    {
        // A log line or a debugger that prints the form must not show the key.
        var form = new ProviderForm("Saved", BaseUrl, "secret-key-value", null);

        Assert.DoesNotContain("secret-key-value", form.ToString());
        Assert.Contains(BaseUrl, form.ToString());
    }

    [Fact]
    public async Task SetJobsAsync_SavesThePlanModel_AndTheDayPlanUsesIt()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var planning = await store.AddProviderWithModelAsync("Second", BaseUrl, "plan-model");

        await store.SetJobsAsync(draft.Id, null, null, planning.Id);

        var plan = await store.GetForJobAsync(AiJob.Plan);
        var drafted = await store.GetForJobAsync(AiJob.Draft);
        Assert.Equal("plan-model", plan!.Model);
        Assert.Equal("first-model", drafted!.Model);
    }

    [Fact]
    public async Task GetForJobAsync_Plan_FallsBackToDrafting_WhenNoPlanModelIsSet()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");

        var plan = await store.GetForJobAsync(AiJob.Plan);

        Assert.Equal(draft.Id, plan!.Id);
        Assert.Null((await store.LoadAsync()).Jobs.PlanModelId);
    }

    [Fact]
    public async Task SetJobsAsync_Refuses_AnUnknownPlanModel_AndChangesNothing()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");

        await Assert.ThrowsAsync<ProviderInputException>(() => store.SetJobsAsync(draft.Id, null, null, "missing1"));

        Assert.Null((await store.LoadAsync()).Jobs.PlanModelId);
    }

    [Fact]
    public async Task DeleteModelAsync_PlanModel_SetsPlanBackToSameAsDrafting()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var planning = await store.AddProviderWithModelAsync("Second", BaseUrl, "plan-model");
        await store.SetJobsAsync(draft.Id, null, null, planning.Id);

        await store.DeleteModelAsync(planning.Id);

        var jobs = (await store.LoadAsync()).Jobs;
        Assert.Equal(draft.Id, jobs.DraftModelId);
        Assert.Null(jobs.PlanModelId);
    }

    [Fact]
    public async Task SetJobsAsync_SavesTheInventoryModel_AndTheInventoryUsesIt()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var inventory = await store.AddProviderWithModelAsync("Second", BaseUrl, "inventory-model");

        await store.SetJobsAsync(draft.Id, null, null, null, inventory.Id);

        var job = await store.GetForJobAsync(AiJob.Inventory);
        var drafted = await store.GetForJobAsync(AiJob.Draft);
        Assert.Equal("inventory-model", job!.Model);
        Assert.Equal("first-model", drafted!.Model);
    }

    [Fact]
    public async Task GetForJobAsync_Inventory_FallsBackToDrafting_WhenNoInventoryModelIsSet()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");

        var job = await store.GetForJobAsync(AiJob.Inventory);

        Assert.Equal(draft.Id, job!.Id);
        Assert.Null((await store.LoadAsync()).Jobs.InventoryModelId);
    }

    [Fact]
    public async Task SetJobsAsync_Refuses_AnUnknownInventoryModel_AndChangesNothing()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");

        await Assert.ThrowsAsync<ProviderInputException>(() => store.SetJobsAsync(draft.Id, null, null, null, "missing1"));

        Assert.Null((await store.LoadAsync()).Jobs.InventoryModelId);
    }

    [Fact]
    public async Task DeleteModelAsync_InventoryModel_SetsInventoryBackToSameAsDrafting()
    {
        using var folder = new TempDirectory();
        var store = new ProviderStore(TestSettings.For(folder.Folder));
        var draft = await store.AddProviderWithModelAsync("First", BaseUrl, "first-model");
        var inventory = await store.AddProviderWithModelAsync("Second", BaseUrl, "inventory-model");
        await store.SetJobsAsync(draft.Id, null, null, null, inventory.Id);

        await store.DeleteModelAsync(inventory.Id);

        var jobs = (await store.LoadAsync()).Jobs;
        Assert.Equal(draft.Id, jobs.DraftModelId);
        Assert.Null(jobs.InventoryModelId);
    }

    static ProviderForm FormNamed(string name)
    {
        return new ProviderForm(name, BaseUrl, null, null);
    }
}
