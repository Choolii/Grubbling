namespace Grubbling.Llm;

// Which model does which job. Learning, the daily review, the day plan and the inventory use their own model when they have one, and otherwise the drafting model.
public sealed partial class ProviderStore
{
    // Both ids must name existing models. The learning, review, plan and inventory models may be null, which means "same as drafting".
    // The plan and inventory models are last among the ids, and optional, so the calls that predate them still work.
    public Task SetJobsAsync(
        string? draftModelId,
        string? learnModelId,
        string? reviewModelId = null,
        string? planModelId = null,
        string? inventoryModelId = null,
        CancellationToken ct = default)
    {
        return ChangeAsync(data => SetJobsIn(
            data,
            draftModelId,
            NullIfBlank(learnModelId),
            NullIfBlank(reviewModelId),
            NullIfBlank(planModelId),
            NullIfBlank(inventoryModelId)), ct);
    }

    // The model for a job, with its provider's connection. Null when the job has no model.
    public async Task<ResolvedModel?> GetForJobAsync(AiJob job, CancellationToken ct = default)
    {
        var data = await ReadAsync(ct);
        return ResolveIn(data, ModelIdFor(data.Jobs, job)) is { } model ? model with { Use = job.ToString() } : null;
    }

    // The model with this id, with its provider's connection. Null when there is no such model.
    public async Task<ResolvedModel?> ResolveAsync(string modelId, CancellationToken ct = default)
    {
        var data = await ReadAsync(ct);
        return ResolveIn(data, modelId);
    }

    static void SetJobsIn(
        ProviderData data,
        string? draftModelId,
        string? learnModelId,
        string? reviewModelId,
        string? planModelId,
        string? inventoryModelId)
    {
        if (!IsKnownModel(data, draftModelId))
        {
            throw new ProviderInputException("The drafting model is not one of the AI models. Pick one from the list.");
        }

        if (learnModelId is not null && !IsKnownModel(data, learnModelId))
        {
            throw new ProviderInputException("The learning model is not one of the AI models. Pick one from the list.");
        }

        if (reviewModelId is not null && !IsKnownModel(data, reviewModelId))
        {
            throw new ProviderInputException("The daily review model is not one of the AI models. Pick one from the list.");
        }

        if (planModelId is not null && !IsKnownModel(data, planModelId))
        {
            throw new ProviderInputException("The day plan model is not one of the AI models. Pick one from the list.");
        }

        if (inventoryModelId is not null && !IsKnownModel(data, inventoryModelId))
        {
            throw new ProviderInputException("The inventory model is not one of the AI models. Pick one from the list.");
        }

        data.Jobs.DraftModelId = draftModelId;
        data.Jobs.LearnModelId = learnModelId;
        data.Jobs.ReviewModelId = reviewModelId;
        data.Jobs.PlanModelId = planModelId;
        data.Jobs.InventoryModelId = inventoryModelId;
    }

    // A job that pointed at a model that is gone is handed on. Drafting goes to the first model left, or to none.
    // Learning, the review, the day plan and the inventory go back to "same as drafting", so they never name a model that is gone.
    static void HandOffJobs(ProviderData data)
    {
        if (!IsKnownModel(data, data.Jobs.DraftModelId))
        {
            data.Jobs.DraftModelId = data.Models.FirstOrDefault()?.Id;
        }

        if (!IsKnownModel(data, data.Jobs.LearnModelId))
        {
            data.Jobs.LearnModelId = null;
        }

        if (!IsKnownModel(data, data.Jobs.ReviewModelId))
        {
            data.Jobs.ReviewModelId = null;
        }

        if (!IsKnownModel(data, data.Jobs.PlanModelId))
        {
            data.Jobs.PlanModelId = null;
        }

        if (!IsKnownModel(data, data.Jobs.InventoryModelId))
        {
            data.Jobs.InventoryModelId = null;
        }
    }

    static bool IsKnownModel(ProviderData data, string? modelId)
    {
        return modelId is not null && data.Models.Any(model => model.Id == modelId);
    }

    // A job with its own model uses that one. Otherwise it uses the drafting model, as the user expects.
    static string? ModelIdFor(AiJobs jobs, AiJob job)
    {
        var own = job switch
        {
            AiJob.Learn => jobs.LearnModelId,
            AiJob.Review => jobs.ReviewModelId,
            AiJob.Plan => jobs.PlanModelId,
            AiJob.Inventory => jobs.InventoryModelId,
            _ => null
        };

        return own ?? jobs.DraftModelId;
    }

    static ResolvedModel? ResolveIn(ProviderData data, string? modelId)
    {
        if (modelId is null)
        {
            return null;
        }

        var model = data.Models.FirstOrDefault(item => item.Id == modelId);
        if (model is null)
        {
            return null;
        }

        var provider = data.Providers.FirstOrDefault(item => item.Id == model.ProviderId);
        return provider is null ? null : ResolvedModel.Of(provider, model);
    }
}
