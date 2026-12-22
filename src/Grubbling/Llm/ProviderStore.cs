using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Llm;

// Keeps the AI providers, their models and the jobs in one JSON file inside the data folder. Register it as a singleton:
// the JsonFile inside holds the lock for that file, and two instances would not share it.
// The models and the jobs are in the other two parts of this class (ProviderStore.Models.cs and ProviderStore.Jobs.cs).
public sealed partial class ProviderStore(GrubblingSettings settings)
{
    const string FileName = "providers.json";

    readonly JsonFile<ProviderData> file = new(Path.Combine(settings.DataDirectory, FileName));

    public Task<ProviderData> LoadAsync(CancellationToken ct = default)
    {
        return ReadAsync(ct);
    }

    public async Task<AiProvider?> GetAsync(string id, CancellationToken ct = default)
    {
        var data = await ReadAsync(ct);
        return data.Providers.FirstOrDefault(provider => provider.Id == id);
    }

    public async Task<AiProvider> AddAsync(ProviderForm form, CancellationToken ct = default)
    {
        ProviderRules.RequireValid(form);

        var provider = new AiProvider();
        CopyForm(provider, form);
        provider.ApiKey = NullIfBlank(form.ApiKey);

        await ChangeAsync(data => data.Providers.Add(provider), ct);
        return provider;
    }

    public async Task<AiProvider> UpdateAsync(string id, ProviderForm form, CancellationToken ct = default)
    {
        ProviderRules.RequireValid(form);

        AiProvider? updated = null;
        await ChangeAsync(data => updated = ReplaceIn(data, id, form), ct);
        return updated ?? throw new ProviderNotFoundException(id);
    }

    // The provider's models go with it, and the jobs that used them are handed on (see HandOffJobs).
    public Task DeleteAsync(string id, CancellationToken ct = default)
    {
        return ChangeAsync(data => RemoveFrom(data, id), ct);
    }

    // A fresh install has no providers.json. When the configuration names an address and a model, such as a developer
    // setup, that becomes the first provider with one model. A file that exists is never seeded again, so a provider the
    // user deleted stays deleted.
    public async Task SeedFromSettingsAsync(CancellationToken ct = default)
    {
        if (File.Exists(file.FilePath) || !IsConfigured())
        {
            return;
        }

        var form = new ProviderForm("From configuration", settings.LlmBaseUrl, settings.LlmApiKey, null);
        var provider = await AddAsync(form, ct);
        await AddModelAsync(provider.Id, new ModelForm(settings.LlmModel, null, null, null), ct);
    }

    bool IsConfigured()
    {
        return !string.IsNullOrWhiteSpace(settings.LlmBaseUrl) && !string.IsNullOrWhiteSpace(settings.LlmModel);
    }

    // Every change runs on a file in the current shape, so a change never adds to the old fields.
    Task ChangeAsync(Action<ProviderData> change, CancellationToken ct)
    {
        return file.ChangeAsync(data =>
        {
            ProviderMigration.ConvertIfOld(data);
            change(data);
        }, ct);
    }

    // An old file is converted and written back once. The next read finds nothing left to convert.
    async Task<ProviderData> ReadAsync(CancellationToken ct)
    {
        var data = await file.LoadAsync(ct);
        if (!ProviderMigration.IsOldShape(data))
        {
            return data;
        }

        await file.ChangeAsync(ProviderMigration.ConvertIfOld, ct);
        return await file.LoadAsync(ct);
    }

    // Returns null when no provider has the id. The caller turns that into a 404.
    static AiProvider? ReplaceIn(ProviderData data, string id, ProviderForm form)
    {
        var provider = data.Providers.FirstOrDefault(item => item.Id == id);
        if (provider is null)
        {
            return null;
        }

        // Read before the copy, because the copy overwrites the old address.
        var addressChanged = provider.BaseUrl != Trimmed(form.BaseUrl);

        CopyForm(provider, form);
        provider.ApiKey = KeyAfterUpdate(provider.ApiKey, form.ApiKey, addressChanged);
        return provider;
    }

    static void RemoveFrom(ProviderData data, string id)
    {
        var removed = data.Providers.RemoveAll(provider => provider.Id == id);
        if (removed == 0)
        {
            throw new ProviderNotFoundException(id);
        }

        data.Models.RemoveAll(model => model.ProviderId == id);
        HandOffJobs(data);
    }

    // The form is checked before this runs, so the name and address are not blank. Trimmed only tidies the spaces around them.
    static void CopyForm(AiProvider provider, ProviderForm form)
    {
        provider.Name = Trimmed(form.Name);
        provider.BaseUrl = Trimmed(form.BaseUrl);
        provider.TimeoutSeconds = form.TimeoutSeconds ?? AiProvider.DefaultTimeoutSeconds;
    }

    // Null keeps the saved key, "" removes it and a value replaces it.
    // A changed address drops the saved key unless the same save sets a new one. Otherwise a key saved for one
    // server could be sent to another server that the user typed in.
    static string? KeyAfterUpdate(string? savedKey, string? sentKey, bool addressChanged)
    {
        if (sentKey is not null)
        {
            return NullIfBlank(sentKey);
        }

        return addressChanged ? null : savedKey;
    }

    static string Trimmed(string? value)
    {
        return value?.Trim() ?? string.Empty;
    }

    static string? NullIfBlank(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
