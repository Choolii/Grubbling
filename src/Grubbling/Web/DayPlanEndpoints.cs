using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Rules;

namespace Grubbling.Web;

// The day plan, for the Home tab and the Instructions page. Nothing here changes a device: a plan made with the button is
// carried out by the planner's next pass, within a minute.
public static class DayPlanEndpoints
{
    public static WebApplication MapDayPlanEndpoints(this WebApplication app)
    {
        app.MapGet("/api/day-plan", LatestAsync);
        app.MapPost("/api/day-plan/remake", RemakeAsync);

        return app;
    }

    // The newest plan, or 204 when no plan has been made yet. The times come back in the home's zone. The adjustments'
    // states are read here too, so the card shows what Grubbling is doing now. The Home tab reads this every 30 seconds,
    // so the zone is the one already known: Home Assistant is asked only when none is.
    static async Task<IResult> LatestAsync(
        DayPlanStore store,
        AdjustmentStateStore states,
        InstructionStore instructions,
        QuotaStore quotas,
        HomeClock clock,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        var plan = await store.LoadAsync(ct);
        if (plan is null)
        {
            return Results.NoContent();
        }

        // Right after a start the zone is not known yet, and then it is read once. A guess of UTC would put every time hours out.
        var zone = clock.KnownZone() ?? await clock.TryZoneAsync(ct) ?? TimeZoneInfo.Utc;
        var records = await states.ListAsync(ct);
        var quotaLines = await QuotaLines.ReadAsync(instructions, quotas, zone, timeProvider.GetUtcNow(), ct);
        return Results.Ok(DayPlanView.Of(plan, zone, records, quotaLines));
    }

    // Makes the plan now, for the button, and returns it the way LatestAsync does. 409 when there is nothing to plan from.
    static async Task<IResult> RemakeAsync(
        DayPlanRunner runner,
        PriceSource prices,
        AdjustmentStateStore states,
        HomeClock clock,
        CancellationToken ct)
    {
        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return Results.Conflict(new { error = "Home Assistant cannot be reached, so there is no plan to make." });
        }

        var plan = await runner.RemakeAsync(zone, await prices.ReadAsync(ct), ct);
        if (plan is null)
        {
            return Results.Conflict(new { error = "There is nothing to plan: no prices yet, or no active adjustment." });
        }

        var records = await states.ListAsync(ct);
        return Results.Ok(DayPlanView.Of(plan, zone, records));
    }
}
