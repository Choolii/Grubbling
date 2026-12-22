using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Prices;

namespace Grubbling.Web;

public static class HomeEndpoints
{
    public static WebApplication MapHomeEndpoints(this WebApplication app)
    {
        app.MapGet("/api/home", GetHomeAsync);
        app.MapGet("/api/home/description", GetDescriptionAsync);
        app.MapPut("/api/home/devices/{entityId}", SaveDeviceAsync);
        app.MapPut("/api/home/price-sensor", SetPriceSensorAsync);
        app.MapPut("/api/home/energy", SetEnergyAsync);

        return app;
    }

    static async Task<IResult> GetHomeAsync(HomeOverview overview, CancellationToken ct)
    {
        var snapshot = await overview.BuildAsync(ct);
        return Results.Ok(snapshot);
    }

    static async Task<IResult> GetDescriptionAsync(HomeOverview overview, CancellationToken ct)
    {
        var snapshot = await overview.BuildAsync(ct);
        return Results.Text(HomeDescription.Describe(snapshot), "text/plain");
    }

    // PUT replaces the whole profile. Fields left out of the body fall back to their defaults,
    // so the UI must send the full profile, not only the field that changed.
    // The route and the body must name the same device. Otherwise a save could land on the wrong one.
    static async Task<IResult> SaveDeviceAsync(
        string entityId,
        DeviceProfile profile,
        DeviceSaver saver,
        CancellationToken ct)
    {
        if (profile.EntityId != entityId)
        {
            return Results.BadRequest(new { error = $"Body entityId '{profile.EntityId}' does not match route '{entityId}'." });
        }

        var result = await saver.SaveAsync(profile, ct);
        if (result.Saved)
        {
            return Results.Ok(profile);
        }

        if (result.NotFound)
        {
            return Results.NotFound(new { error = result.Problem });
        }

        return Results.BadRequest(new { error = result.Problem });
    }

    // PUT replaces all the energy settings. The planner reads them on its next pass.
    static async Task<IResult> SetEnergyAsync(EnergySettings settings, HomeStore store, CancellationToken ct)
    {
        var problem = EnergySettingsRules.Problem(settings);
        if (problem is not null)
        {
            return Results.BadRequest(new { error = problem });
        }

        await store.SetEnergyAsync(settings, ct);
        return Results.Ok(settings);
    }

    // Without a recipe the default recipe is used, as before recipes existed, and nothing is proved. With a recipe, the
    // same proof as the learner runs first, and a recipe that does not pass is not saved.
    static async Task<IResult> SetPriceSensorAsync(
        PriceSensorRequest request,
        HomeAssistantClient homeAssistant,
        HomeStore store,
        HomeClock clock,
        PriceProof proof,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.EntityId))
        {
            return Results.BadRequest(new { error = "entityId is empty." });
        }

        if (!await homeAssistant.EntityExistsAsync(request.EntityId, ct))
        {
            return Results.NotFound(new { error = $"Home Assistant has no entity '{request.EntityId}'." });
        }

        if (request.Recipe is null)
        {
            await store.SetPriceSensorAsync(request.EntityId, null, ct);
            return Results.Ok(new { entityId = request.EntityId });
        }

        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return Results.Json(
                new { error = "Grubbling has not read the home's time zone yet. Try again in a minute." },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var services = await SensorServices.LoadAsync(homeAssistant, request.EntityId, ct);
        var outcome = await proof.ProveAsync(request.Recipe, request.EntityId, services, zone, ct);
        if (outcome.Preview is null)
        {
            return Results.BadRequest(new { error = $"The recipe was not saved: {outcome.Problem}." });
        }

        await store.SetPriceSensorAsync(request.EntityId, request.Recipe, ct);
        return Results.Ok(new { entityId = request.EntityId, preview = outcome.Preview });
    }
}

// Recipe is optional. Without it the sensor uses the default recipe.
public sealed record PriceSensorRequest(string EntityId, PriceRecipe? Recipe);
