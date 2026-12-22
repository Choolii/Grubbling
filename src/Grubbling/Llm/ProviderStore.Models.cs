namespace Grubbling.Llm;

// The models under each provider. A model is one name the API knows, with the reasoning level and speed the user chose.
// Each change checks the form first, so a refused form never reaches the file.
public sealed partial class ProviderStore
{
    public async Task<AiModel> AddModelAsync(string providerId, ModelForm form, CancellationToken ct = default)
    {
        ModelRules.RequireValid(form);

        var model = new AiModel { ProviderId = providerId };
        CopyModelForm(model, form);

        await ChangeAsync(data => AddModelTo(data, model), ct);
        return model;
    }

    public async Task<AiModel> UpdateModelAsync(string modelId, ModelForm form, CancellationToken ct = default)
    {
        ModelRules.RequireValid(form);

        AiModel? updated = null;
        await ChangeAsync(data => updated = ReplaceModelIn(data, modelId, form), ct);
        return updated ?? throw new ModelNotFoundException(modelId);
    }

    public Task DeleteModelAsync(string modelId, CancellationToken ct = default)
    {
        return ChangeAsync(data => RemoveModelFrom(data, modelId), ct);
    }

    static void AddModelTo(ProviderData data, AiModel model)
    {
        if (!data.Providers.Any(provider => provider.Id == model.ProviderId))
        {
            throw new ProviderNotFoundException(model.ProviderId);
        }

        data.Models.Add(model);

        // The first model ever added drafts, so one model is enough to start using the AI.
        data.Jobs.DraftModelId ??= model.Id;
    }

    // Returns null when no model has the id. The caller turns that into a 404.
    static AiModel? ReplaceModelIn(ProviderData data, string modelId, ModelForm form)
    {
        var model = data.Models.FirstOrDefault(item => item.Id == modelId);
        if (model is null)
        {
            return null;
        }

        CopyModelForm(model, form);
        return model;
    }

    static void RemoveModelFrom(ProviderData data, string modelId)
    {
        var removed = data.Models.RemoveAll(model => model.Id == modelId);
        if (removed == 0)
        {
            throw new ModelNotFoundException(modelId);
        }

        HandOffJobs(data);
    }

    static void CopyModelForm(AiModel model, ModelForm form)
    {
        model.Model = Trimmed(form.Model);
        model.Temperature = form.Temperature;
        model.ReasoningEffort = NullIfBlank(form.ReasoningEffort);
        model.Speed = NullIfBlank(form.Speed);
        model.PriceIn = form.PriceIn;
        model.PriceOut = form.PriceOut;
    }
}
