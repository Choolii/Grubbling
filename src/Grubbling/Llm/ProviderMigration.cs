namespace Grubbling.Llm;

// Turns a providers.json from before models existed into the current shape. Each old provider keeps its id and gets one
// model with that same id, so an instruction that names the old provider still names a model that works. The old default
// becomes the drafting job. Nothing is asked of the user.
public static class ProviderMigration
{
    public static bool IsOldShape(ProviderData data)
    {
        return data.LegacyDefaultId is not null || data.Providers.Any(provider => provider.LegacyModel is not null);
    }

    // The old fields are cleared here, so the next save leaves them out of the file for good.
    public static void ConvertIfOld(ProviderData data)
    {
        if (!IsOldShape(data))
        {
            return;
        }

        foreach (var provider in data.Providers)
        {
            data.Models.Add(ModelFrom(provider));
            provider.LegacyModel = null;
            provider.LegacyTemperature = null;
        }

        data.Jobs.DraftModelId = DraftFrom(data);
        data.LegacyDefaultId = null;
    }

    static AiModel ModelFrom(AiProvider provider)
    {
        return new AiModel
        {
            Id = provider.Id,
            ProviderId = provider.Id,
            Model = provider.LegacyModel ?? string.Empty,
            Temperature = provider.LegacyTemperature
        };
    }

    // The old default names a provider, and that provider's model has the same id. If the default is gone, the first model drafts.
    static string? DraftFrom(ProviderData data)
    {
        if (data.Models.Any(model => model.Id == data.LegacyDefaultId))
        {
            return data.LegacyDefaultId;
        }

        return data.Models.FirstOrDefault()?.Id;
    }
}
