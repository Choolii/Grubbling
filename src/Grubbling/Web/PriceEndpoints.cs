using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Planner;
using Grubbling.Prices;

namespace Grubbling.Web;

public static class PriceEndpoints
{
    public static WebApplication MapPriceEndpoints(this WebApplication app)
    {
        app.MapGet("/api/prices", GetPricesAsync);
        app.MapPost("/api/prices/learn", LearnAsync).AddEndpointFilter(LlmGate.RequireLearnAsync);
        app.MapPost("/api/prices/notice/{id}/dismiss", DismissNotice);
        app.MapPut("/api/prices/online-lookup", SetOnlineLookupAsync);
        app.MapPut("/api/prices/forecast", SetForecastAsync);
        app.MapGet("/api/prices/forecast", GetForecastAsync);

        return app;
    }

    // The Settings choice of price area for the forecast. An empty zone turns the forecast off.
    static async Task<IResult> SetForecastAsync(ForecastRequest request, HomeStore store, CancellationToken ct)
    {
        var zone = request.Zone?.Trim() ?? string.Empty;
        if (zone.Length == 0)
        {
            await store.SetPriceForecastAsync(null, ct);
            return Results.Ok(new { zone = (string?)null });
        }

        if (!PriceForecastSource.SpotNordZones.Contains(zone))
        {
            return Results.BadRequest(new { error = $"'{zone}' is not a price area the forecast knows." });
        }

        await store.SetPriceForecastAsync(PriceForecastSource.SpotNord(zone), ct);
        return Results.Ok(new { zone });
    }

    // Today's and tomorrow's prices from the price sensor, for the chart. With no sensor set, the answer is empty.
    // The description says what the saved recipe reads, so the Settings page can show it.
    static async Task<IResult> GetPricesAsync(PriceSource source, HomeStore store, CancellationToken ct)
    {
        var prices = await source.ReadAsync(ct);
        if (prices is null)
        {
            return Results.Ok(new { unit = (string?)null, slots = new List<PriceSlot>(), recipeDescription = (string?)null });
        }

        var home = await store.LoadAsync(ct);
        var description = (home.PriceRecipe ?? PriceRecipe.Default()).Description;
        return Results.Ok(new { unit = prices.Unit, slots = prices.Slots, recipeDescription = description });
    }

    // The forecast for the days after the published prices, so the Home chart can draw them.
    static async Task<IResult> GetForecastAsync(PriceOutlook outlook, CancellationToken ct)
    {
        return Results.Ok(await outlook.ReadAsync(ct));
    }

    // Learning asks the AI, which can be slow. A recipe that does not pass is answered with ok false and the reason,
    // because the Settings card shows that reason. Only a failure outside the user's control is an HTTP error.
    static async Task<IResult> LearnAsync(
        LearnRequest? request,
        PriceRecipeLearner learner,
        ProviderStore providers,
        HomeAssistantClient homeAssistant,
        CancellationToken ct)
    {
        var entityId = request?.EntityId?.Trim() ?? string.Empty;
        if (entityId.Length == 0)
        {
            return Results.BadRequest(new { error = "entityId is empty." });
        }

        if (!await homeAssistant.EntityExistsAsync(entityId, ct))
        {
            return Results.NotFound(new { error = $"Home Assistant has no entity '{entityId}'." });
        }

        var model = await providers.GetForJobAsync(AiJob.Learn, ct);
        if (model is null)
        {
            return Results.Json(new { error = NoAiProviderException.NotSetUpMessage }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        try
        {
            var learned = await learner.LearnAsync(model, entityId, ct);
            return Results.Ok(new { ok = true, recipe = learned.Recipe, preview = learned.Preview, error = (string?)null });
        }
        catch (RecipeLearnFailedException ex)
        {
            return Results.Ok(new { ok = false, recipe = (object?)null, preview = (object?)null, error = ex.Message });
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // The provider's own timeout fired. Local models are slow, so this is a real case.
            return Results.Json(
                new { error = "Home Assistant or the AI took too long to answer. Try again." },
                statusCode: StatusCodes.Status504GatewayTimeout);
        }
        catch (HttpRequestException ex)
        {
            return Results.Json(
                new { error = $"Home Assistant or the AI service failed: {ex.Message}" },
                statusCode: StatusCodes.Status502BadGateway);
        }
    }

    // The user closed the notice on Today. A notice that came later stays.
    static IResult DismissNotice(string id, PriceNotices notices)
    {
        notices.Dismiss(id);
        return Results.NoContent();
    }

    // The Settings checkbox. Off means learning never reads the integration's documentation.
    static async Task<IResult> SetOnlineLookupAsync(OnlineLookupRequest request, HomeStore store, CancellationToken ct)
    {
        await store.SetAllowOnlineLookupAsync(request.Allow, ct);
        return Results.Ok(new { allowOnlineLookup = request.Allow });
    }
}

public sealed record LearnRequest(string? EntityId);

public sealed record OnlineLookupRequest(bool Allow);

public sealed record ForecastRequest(string? Zone);
