using Microsoft.Extensions.Logging;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Planner;

namespace Grubbling.Prices;

// When the saved recipe stops reading today's prices, Grubbling learns the sensor again by itself. This is the only AI call
// outside Settings. It is still safe: the AI writes data, and the same proof checks that data before it is used.
// It runs at most once per local day, so a sensor that stays broken does not cost an AI call on every pass.
// It runs after planning, so a slow or failing AI call never delays or breaks a plan.
public sealed class PriceSelfHealer(
    HomeStore store,
    ProviderStore providers,
    PriceRecipeLearner learner,
    DeviceLookup lookup,
    HomeClock clock,
    ActionLog log,
    PriceNotices notices,
    TimeProvider timeProvider,
    ILogger<PriceSelfHealer> logger)
{
    // Today's prices are out well before midnight. An hour after midnight with none is late enough to call the recipe broken.
    static readonly TimeSpan GraceAfterMidnight = TimeSpan.FromHours(1);

    // The provider's own timeout is longer than this. The cap keeps a slow model from holding the self-healing for minutes.
    static readonly TimeSpan LearnCap = TimeSpan.FromSeconds(90);

    // Called after each planning pass, with the prices that pass read. Does nothing while the prices are fine or while
    // the sensor is only unavailable.
    public async Task CheckAsync(PriceList prices, CancellationToken ct)
    {
        var home = await store.LoadAsync(ct);
        var sensorId = home.PriceSensorEntityId;
        if (string.IsNullOrWhiteSpace(sensorId))
        {
            return;
        }

        // The read failed because Home Assistant or the price service did not answer. That is an outage, and a new
        // recipe cannot fix it, so nothing is learned. The next pass tries again.
        if (prices.ReadFailed)
        {
            logger.LogWarning("Not checking the price reading: Home Assistant or the price service did not answer. The next pass tries again.");
            return;
        }

        var sensor = await lookup.FindStateAsync(sensorId, ct);
        if (sensor is null || IsWaiting(sensor))
        {
            return;
        }

        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            return;
        }

        var nowUtc = timeProvider.GetUtcNow();
        if (BrokenReason(prices, zone, nowUtc) is null)
        {
            notices.ClearWarning();
            await LearnTomorrowIfNewAsync(home.PriceRecipe, sensor, prices, zone, nowUtc, ct);
            return;
        }

        await LearnOrWarnAsync(sensorId, zone, nowUtc, ct);
    }

    // The attribute names the sensor has now but did not have when its recipe was learned, while tomorrow has no prices.
    // Empty when tomorrow is already read, or when the recipe does not say what it saw. Some sensors add tomorrow's
    // prices as new attributes once they are published, so a recipe learned in the morning cannot know their names.
    internal static List<string> NewNamesWithoutTomorrow(
        PriceRecipe? recipe,
        EntityState sensor,
        PriceList prices,
        TimeZoneInfo zone,
        DateTimeOffset nowUtc)
    {
        if (recipe?.SeenAttributes is not { } seen)
        {
            return [];
        }

        var tomorrow = PriceTime.DateOf(nowUtc, zone).AddDays(1);
        if (PriceProof.SlotsOnDay(prices.Slots, zone, tomorrow).Count > 0)
        {
            return [];
        }

        return sensor.Attributes.Keys
            .Where(name => !seen.Contains(name))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    // Learns the sensor again when new attributes may hold tomorrow's prices. The new recipe is kept only when it reads
    // tomorrow, so a working recipe is never swapped for one that is no better. A failure is only logged: today's prices
    // still read fine, so there is nothing to warn the user about.
    async Task LearnTomorrowIfNewAsync(
        PriceRecipe? recipe,
        EntityState sensor,
        PriceList prices,
        TimeZoneInfo zone,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var newNames = NewNamesWithoutTomorrow(recipe, sensor, prices, zone, nowUtc);
        if (newNames.Count == 0)
        {
            return;
        }

        var today = PriceTime.DateOf(nowUtc, zone);
        if (!notices.TryMarkTomorrowLearning(today, newNames))
        {
            return;
        }

        var model = await providers.GetForJobAsync(AiJob.Learn, ct);
        if (model is null)
        {
            return;
        }

        using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cap.CancelAfter(LearnCap);
        try
        {
            var learned = await learner.LearnAsync(model, sensor.EntityId, cap.Token);
            if (PriceTime.DateOf(learned.Preview.LastUtc, zone) <= today)
            {
                logger.LogInformation("Learned {SensorId} again for its new attributes, but the result still has no prices for tomorrow, so it was not kept.", sensor.EntityId);
                return;
            }

            await SaveTomorrowAsync(sensor.EntityId, learned, nowUtc, ct);
        }
        catch (Exception ex) when (IsLearnFailure(ex, ct))
        {
            logger.LogWarning(ex, "Learning the price sensor {SensorId} again for tomorrow's prices did not work.", sensor.EntityId);
        }
    }

    async Task SaveTomorrowAsync(string sensorId, LearnResult learned, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var saved = await store.ReplacePriceRecipeAsync(sensorId, learned.Recipe, ct);
        if (!saved)
        {
            logger.LogInformation("The price sensor changed while it was learned again, so the new recipe for {SensorId} was dropped.", sensorId);
            return;
        }

        var description = learned.Recipe.Description.TrimEnd('.');
        await log.AddAsync(new LogEntry
        {
            TimeUtc = nowUtc,
            Kind = LogKinds.Learned,
            EntityId = sensorId,
            Message = $"Tomorrow's prices showed up on the price sensor, so Grubbling learned it again: {description}.",
            Details = LearnedDetails.Of(learned)
        }, ct);

        notices.Show("Price reading updated for tomorrow's prices", "success");
    }

    // The reason today's prices are missing, or null when they are there. Only a day with no prices an hour after local
    // midnight counts. A sensor that lags a slot, or shows a value that differs from the list, does not: sensors update on
    // their own schedule, so a state that is a few seconds or minutes behind is not a changed format.
    internal static string? BrokenReason(PriceList prices, TimeZoneInfo zone, DateTimeOffset nowUtc)
    {
        var today = PriceTime.DateOf(nowUtc, zone);
        if (PriceProof.SlotsOnDay(prices.Slots, zone, today).Count > 0)
        {
            return null;
        }

        return IsPastGrace(nowUtc, zone) ? "there are no prices for today" : null;
    }

    // An unavailable or unknown sensor means Home Assistant is not answering yet. That is not a broken recipe.
    internal static bool IsWaiting(EntityState sensor)
    {
        return sensor.State is "unavailable" or "unknown";
    }

    static bool IsPastGrace(DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        return TimeZoneInfo.ConvertTime(nowUtc, zone).TimeOfDay > GraceAfterMidnight;
    }

    async Task LearnOrWarnAsync(string sensorId, TimeZoneInfo zone, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var today = PriceTime.DateOf(nowUtc, zone);
        var model = await providers.GetForJobAsync(AiJob.Learn, ct);
        if (model is null)
        {
            await WarnOnceAsync(sensorId, today, nowUtc, ct);
            return;
        }

        if (!notices.TryMarkLearning(today))
        {
            await WarnOnceAsync(sensorId, today, nowUtc, ct);
            return;
        }

        using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cap.CancelAfter(LearnCap);
        try
        {
            var learned = await learner.LearnAsync(model, sensorId, cap.Token);
            await SaveLearnedAsync(sensorId, learned, nowUtc, ct);
        }
        catch (Exception ex) when (IsLearnFailure(ex, ct))
        {
            logger.LogWarning(ex, "Learning the price sensor {SensorId} again did not work.", sensorId);
            await WarnOnceAsync(sensorId, today, nowUtc, ct);
        }
    }

    // The new recipe replaces the old one, which is kept as PreviousRecipe. The user sees it in the log and on Today.
    async Task SaveLearnedAsync(string sensorId, LearnResult learned, DateTimeOffset nowUtc, CancellationToken ct)
    {
        var saved = await store.ReplacePriceRecipeAsync(sensorId, learned.Recipe, ct);
        if (!saved)
        {
            // The user picked another sensor while this one was learned. The recipe is for the old sensor, so it is dropped.
            logger.LogInformation("The price sensor changed while it was learned again, so the new recipe for {SensorId} was dropped.", sensorId);
            return;
        }

        var description = learned.Recipe.Description.TrimEnd('.');
        await log.AddAsync(new LogEntry
        {
            TimeUtc = nowUtc,
            Kind = LogKinds.Learned,
            EntityId = sensorId,
            Message = $"The price sensor changed, so Grubbling learned it again: {description}.",
            Details = LearnedDetails.Of(learned)
        }, ct);

        notices.Show("Price reading updated", "success");
    }

    async Task WarnOnceAsync(string sensorId, DateOnly today, DateTimeOffset nowUtc, CancellationToken ct)
    {
        if (!notices.TryMarkWarning(today))
        {
            return;
        }

        await log.AddAsync(new LogEntry
        {
            TimeUtc = nowUtc,
            Kind = LogKinds.Warning,
            EntityId = sensorId,
            Message = "Grubbling could not read today's prices, and learning the sensor again did not work. Check the price sensor in Settings."
        }, ct);

        notices.Show("Could not read today's prices", "warning");
    }

    // The failures that mean learning did not work: the AI or Home Assistant did not answer, the answer did not pass,
    // the provider is set up wrong, or the cap ran out. A cancelled pass is not one of them, so it still stops the caller.
    static bool IsLearnFailure(Exception ex, CancellationToken ct)
    {
        if (ex is RecipeLearnFailedException or HttpRequestException or InvalidOperationException)
        {
            return true;
        }

        return ex is OperationCanceledException && !ct.IsCancellationRequested;
    }
}
