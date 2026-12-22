using Grubbling.Llm;

namespace Grubbling.Tests.Fakes;

public static class ProviderFixtures
{
    // A provider with one model under it, made the way the Settings tab makes them. Returns the model.
    public static async Task<AiModel> AddProviderWithModelAsync(this ProviderStore store, string name, string baseUrl, string model)
    {
        var provider = await store.AddAsync(new ProviderForm(name, baseUrl, null, null));
        return await store.AddModelAsync(provider.Id, new ModelForm(model, null, null, null));
    }
}
