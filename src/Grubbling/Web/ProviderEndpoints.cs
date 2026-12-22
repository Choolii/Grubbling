using System.Diagnostics;
using Grubbling.Llm;

namespace Grubbling.Web;

// The AI settings. A provider is one connection, a model is one model on it, and the jobs say which model drafts and
// which one learns. No answer carries a key: the panel only learns whether one is saved.
public static class ProviderEndpoints
{
    // The test asks for a JSON answer, the same as the drafter does, so a model that cannot answer JSON shows it here.
    const string TestSystemPrompt = "Reply with the JSON object {\"ok\": true}.";
    const string TestMessage = "ping";

    // The panel shows a short piece of the answer, not all of it.
    const int MaxReplyLength = 200;

    public static WebApplication MapProviderEndpoints(this WebApplication app)
    {
        app.MapGet("/api/providers", ListAsync);
        app.MapPost("/api/providers", AddAsync);
        app.MapPut("/api/providers/{id}", UpdateAsync);
        app.MapDelete("/api/providers/{id}", DeleteAsync);
        app.MapGet("/api/providers/{id}/available-models", AvailableModelsAsync);

        app.MapPost("/api/providers/{id}/models", AddModelAsync);
        app.MapPut("/api/models/{id}", UpdateModelAsync);
        app.MapDelete("/api/models/{id}", DeleteModelAsync);
        app.MapPost("/api/models/{id}/test", TestModelAsync);

        app.MapPut("/api/ai-jobs", SetJobsAsync);

        return app;
    }

    static async Task<IResult> ListAsync(ProviderStore store, CancellationToken ct)
    {
        var data = await store.LoadAsync(ct);
        var views = data.Providers.Select(provider => ViewOf(provider, data.Models)).ToList();
        return Results.Ok(new ProviderListView(views, data.Jobs));
    }

    static Task<IResult> AddAsync(ProviderForm form, ProviderStore store, CancellationToken ct)
    {
        return RunAsync(async () =>
        {
            var provider = await store.AddAsync(form, ct);
            return Results.Ok(ViewOf(provider, []));
        });
    }

    static Task<IResult> UpdateAsync(string id, ProviderForm form, ProviderStore store, CancellationToken ct)
    {
        return RunAsync(async () =>
        {
            var provider = await store.UpdateAsync(id, form, ct);
            var data = await store.LoadAsync(ct);
            return Results.Ok(ViewOf(provider, data.Models));
        });
    }

    static Task<IResult> DeleteAsync(string id, ProviderStore store, CancellationToken ct)
    {
        return RunAsync(async () =>
        {
            await store.DeleteAsync(id, ct);
            return Results.NoContent();
        });
    }

    static Task<IResult> AvailableModelsAsync(string id, ProviderStore store, LlmClient llm, CancellationToken ct)
    {
        return RunAsync(async () =>
        {
            var provider = await store.GetAsync(id, ct) ?? throw new ProviderNotFoundException(id);
            return Results.Ok(await ListModelsAnswerAsync(provider, llm, ct));
        });
    }

    static Task<IResult> AddModelAsync(string id, ModelForm form, ProviderStore store, CancellationToken ct)
    {
        return RunAsync(async () => Results.Ok(ModelViewOf(await store.AddModelAsync(id, form, ct))));
    }

    static Task<IResult> UpdateModelAsync(string id, ModelForm form, ProviderStore store, CancellationToken ct)
    {
        return RunAsync(async () => Results.Ok(ModelViewOf(await store.UpdateModelAsync(id, form, ct))));
    }

    static Task<IResult> DeleteModelAsync(string id, ProviderStore store, CancellationToken ct)
    {
        return RunAsync(async () =>
        {
            await store.DeleteModelAsync(id, ct);
            return Results.NoContent();
        });
    }

    static Task<IResult> TestModelAsync(string id, ProviderStore store, LlmClient llm, CancellationToken ct)
    {
        return RunAsync(async () =>
        {
            var model = await store.ResolveAsync(id, ct) ?? throw new ModelNotFoundException(id);
            return Results.Ok(await RunTestAsync(model with { Use = AiUses.Test }, llm, ct));
        });
    }

    static Task<IResult> SetJobsAsync(JobsRequest? request, ProviderStore store, CancellationToken ct)
    {
        return RunAsync(async () =>
        {
            await store.SetJobsAsync(
                request?.DraftModelId,
                request?.LearnModelId,
                request?.ReviewModelId,
                request?.PlanModelId,
                request?.InventoryModelId,
                ct);
            var data = await store.LoadAsync(ct);
            return Results.Ok(data.Jobs);
        });
    }

    // The server lists its models, and the panel offers them. A failed listing is an answer, like a failed test,
    // so it comes back with status 200 and the reason in it.
    static async Task<object> ListModelsAnswerAsync(AiProvider provider, LlmClient llm, CancellationToken ct)
    {
        try
        {
            var names = await llm.ListModelNamesAsync(provider, ct);
            return new { ok = true, models = names };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new { ok = false, error = $"No answer within {provider.TimeoutSeconds} seconds." };
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            return new { ok = false, error = ex.Message };
        }
    }

    // A failed test is still an answer, so it comes back with status 200 and the reason in it.
    // Only a bad request to Grubbling itself would be an API error.
    static async Task<object> RunTestAsync(ResolvedModel model, LlmClient llm, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var reply = await llm.CompleteJsonAsync(model, TestSystemPrompt, [ChatMessage.User(TestMessage)], ct);
            return new { ok = true, seconds = Math.Round(watch.Elapsed.TotalSeconds, 1), reply = Shorten(reply) };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new { ok = false, error = $"No answer within {model.TimeoutSeconds} seconds." };
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            return new { ok = false, error = ex.Message };
        }
    }

    static string Shorten(string reply)
    {
        return reply.Length > MaxReplyLength ? reply[..MaxReplyLength] : reply;
    }

    // The key itself never leaves the server. The panel only learns whether one is saved.
    static ProviderView ViewOf(AiProvider provider, List<AiModel> models)
    {
        var own = models.Where(model => model.ProviderId == provider.Id).Select(ModelViewOf).ToList();
        return new ProviderView(
            provider.Id,
            provider.Name,
            provider.BaseUrl,
            !string.IsNullOrEmpty(provider.ApiKey),
            provider.TimeoutSeconds,
            own);
    }

    static ModelView ModelViewOf(AiModel model)
    {
        return new ModelView(model.Id, model.Model, model.Temperature, model.ReasoningEffort, model.Speed, model.PriceIn, model.PriceOut);
    }

    // Maps the settings errors to status codes, so each handler stays short.
    static async Task<IResult> RunAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (ProviderInputException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
        catch (ProviderNotFoundException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
        catch (ModelNotFoundException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
    }
}

public sealed record ProviderView(
    string Id,
    string Name,
    string BaseUrl,
    bool HasKey,
    int TimeoutSeconds,
    List<ModelView> Models);

public sealed record ModelView(
    string Id,
    string Model,
    double? Temperature,
    string? ReasoningEffort,
    string? Speed,
    decimal? PriceIn,
    decimal? PriceOut);

public sealed record ProviderListView(List<ProviderView> Providers, AiJobs Jobs);

// The ids name models. A null learning, review, plan or inventory model means "same as drafting".
public sealed record JobsRequest(string? DraftModelId, string? LearnModelId, string? ReviewModelId, string? PlanModelId, string? InventoryModelId);
