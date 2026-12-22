using System.Globalization;
using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Prices;

// What a recipe reads from: the price sensor as Home Assistant has it now, and for the service shape the service's answer
// for today and for tomorrow. ReadFailed is set when today's answer or the config entry could not be read because of a
// transport failure, which is an outage. A missing answer for tomorrow is normal before the prices are out, so it is not.
public sealed record PriceInputs(EntityState? Sensor, JsonElement? TodayAnswer, JsonElement? TomorrowAnswer, bool ReadFailed = false);

// Gathers what a recipe reads from Home Assistant. Turning those into prices is PriceRecipeReader's job.
public sealed class PriceFeed(
    DeviceLookup lookup,
    HomeAssistantClient homeAssistant,
    ServiceAnswerCache cache,
    ILogger<PriceFeed> logger)
{
    public async Task<PriceInputs> ReadAsync(PriceRecipe recipe, string sensorId, DateOnly today, CancellationToken ct = default)
    {
        var sensor = await lookup.FindStateAsync(sensorId, ct);
        if (sensor is null || recipe.Shape != PriceShapes.ServiceResponse || recipe.ServiceResponse is null)
        {
            return new PriceInputs(sensor, null, null);
        }

        var configEntry = await TryConfigEntryAsync(sensorId, ct);
        if (configEntry.Failed)
        {
            return new PriceInputs(sensor, null, null, ReadFailed: true);
        }

        // Without a config entry the service cannot be called, so the answers are missing and the prices are empty.
        if (configEntry.Id is null)
        {
            return new PriceInputs(sensor, null, null);
        }

        var todayAnswer = await AnswerForAsync(recipe.ServiceResponse, today, configEntry.Id, today, ct);
        var tomorrowAnswer = await AnswerForAsync(recipe.ServiceResponse, today.AddDays(1), configEntry.Id, today, ct);
        return new PriceInputs(sensor, todayAnswer.Json, tomorrowAnswer.Json, todayAnswer.Failed);
    }

    // The config entry id is looked up on every pass, which is one small template call. A failed lookup is logged in one
    // plain line, and the read reports the failure instead of throwing, so the planner pass goes on.
    async Task<(string? Id, bool Failed)> TryConfigEntryAsync(string sensorId, CancellationToken ct)
    {
        try
        {
            return (await homeAssistant.GetConfigEntryIdAsync(sensorId, ct), false);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Could not read the config entry of {SensorId} from Home Assistant: {Message}", sensorId, ex.Message);
            return (null, true);
        }
    }

    // The answer for one day. A call is cached with its failure for ten minutes, so a service that is down, or tomorrow's
    // prices that are not out yet, is asked every ten minutes, not every pass. The log says so once per asked call.
    async Task<ServiceAnswer> AnswerForAsync(ServiceResponseShape shape, DateOnly forDay, string configEntry, DateOnly today, CancellationToken ct)
    {
        var data = FillData(shape.Data, forDay, configEntry);
        var call = $"{shape.Domain}.{shape.Service}|{JsonSerializer.Serialize(data)}";

        var cached = cache.Get(today, call);
        if (cached is not null)
        {
            return cached;
        }

        var answer = await CallAsync(shape, data, forDay == today, ct);
        cache.Put(today, call, answer);
        return answer;
    }

    async Task<ServiceAnswer> CallAsync(ServiceResponseShape shape, Dictionary<string, object?> data, bool isToday, CancellationToken ct)
    {
        try
        {
            var json = await homeAssistant.CallServiceForResponseAsync(shape.Domain, shape.Service, data, ct);
            return new ServiceAnswer(json, Failed: false);
        }
        catch (HttpRequestException ex)
        {
            // The message only, not the exception: a stack trace every ten minutes would bury the log.
            if (isToday)
            {
                logger.LogWarning("The price service {Domain}.{Service} failed for today: {Message}", shape.Domain, shape.Service, ex.Message);
            }
            else
            {
                logger.LogDebug("Tomorrow's prices are not out yet: {Domain}.{Service} answered {Message}", shape.Domain, shape.Service, ex.Message);
            }

            return new ServiceAnswer(null, Failed: true);
        }
    }

    // Only text values change. Numbers, lists and the rest are sent as the recipe wrote them.
    static Dictionary<string, object?> FillData(Dictionary<string, JsonElement> data, DateOnly day, string configEntry)
    {
        var filled = new Dictionary<string, object?>();
        foreach (var (name, value) in data)
        {
            if (value.ValueKind != JsonValueKind.String)
            {
                filled[name] = value;
                continue;
            }

            filled[name] = FillText(value.GetString() ?? string.Empty, day, configEntry);
        }

        return filled;
    }

    static string FillText(string text, DateOnly day, string configEntry)
    {
        return text
            .Replace("{date}", day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{config_entry}", configEntry, StringComparison.Ordinal);
    }
}
