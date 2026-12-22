using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace Grubbling.Mcp;

// The price part of the Home page as MCP tools: the price sensor and its learned recipe, the forecast area, the price notice
// and the online lookup. Each tool calls the page's own API (see McpApi), so it reads and checks exactly what the page does.
// A tool that changes something runs through McpChanges: only a client with the right may, and it is written on the timeline.
[McpServerToolType]
public sealed class McpPriceTools
{
    // Reads
    [McpServerTool(Name = "get_prices", ReadOnly = true)]
    [Description("Returns today's and tomorrow's electricity prices from the price sensor, with the unit and the price recipe in use. Empty when no price sensor is set.")]
    public static Task<string> GetPricesAsync(McpApi api, CancellationToken cancellationToken = default)
    {
        return api.GetAsync("api/prices", cancellationToken);
    }

    // Changes: prices

    [McpServerTool(Name = "get_economy", ReadOnly = true)]
    [Description("What the AI cost and what the goals saved over the last days, the same as the Economy tab. A cost is null when a model has no price.")]
    public static Task<string> GetEconomyAsync(
        McpApi api,
        [Description("How many days back, 1 to 400. Leave out for 30.")] int? days = null,
        CancellationToken cancellationToken = default)
    {
        var path = days is null ? "api/economy" : $"api/economy?days={days}";
        return api.GetAsync(path, cancellationToken);
    }

    [McpServerTool(Name = "get_days_ahead", ReadOnly = true)]
    [Description("The AI's newest look at the coming days, from the published prices and the price forecast, the same as the Days ahead card on the Home tab. Each day is cheap, normal or expensive, with a note, and sure is false when it rests on an uncertain forecast. Empty when none is made yet.")]
    public static Task<string> GetDaysAheadAsync(McpApi api, CancellationToken cancellationToken = default)
    {
        return api.GetAsync("api/days-ahead", cancellationToken);
    }

    [McpServerTool(Name = "set_price_sensor", ReadOnly = false)]
    [Description("Sets the Home Assistant entity that holds electricity prices, the same as the price sensor on the Home page. Needs the client's right to change Grubbling.")]
    public static Task<string> SetPriceSensorAsync(
        McpApi api,
        McpChanges changes,
        [Description("The price sensor's entity id, from get_home (price sensor candidates) or learn_price_recipe.")] string entity_id,
        [Description("The recipe JSON that learn_price_recipe answered with, to save with the sensor. Left out uses the default recipe.")] string? recipe_json = null,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Set the price sensor to {entity_id}",
            () => SavePriceSensorAsync(api, entity_id, recipe_json, cancellationToken),
            cancellationToken);
    }

    static async Task<string> SavePriceSensorAsync(McpApi api, string entityId, string? recipeJson, CancellationToken ct)
    {
        JsonElement? recipe = null;
        if (recipeJson is not null)
        {
            try
            {
                recipe = JsonSerializer.Deserialize<JsonElement>(recipeJson);
            }
            catch (JsonException)
            {
                return JsonSerializer.Serialize(new { mcpError = 400, answer = new { error = "recipe_json is not valid JSON." } });
            }
        }

        return await api.PutAsync("api/home/price-sensor", new { entityId, recipe }, ct);
    }

    [McpServerTool(Name = "learn_price_recipe", ReadOnly = false)]
    [Description("Asks the AI to learn how a price sensor is read, and proves the recipe. Answers with the recipe and a preview, or with the reason it did not pass. Pass the recipe to set_price_sensor to save it. Needs the client's right to change Grubbling.")]
    public static Task<string> LearnPriceRecipeAsync(
        McpApi api,
        McpChanges changes,
        [Description("The price sensor's entity id, from get_home (price sensor candidates).")] string entity_id,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Learned the price recipe of {entity_id}",
            () => api.PostAsync("api/prices/learn", new { entityId = entity_id }, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "set_price_forecast", ReadOnly = false)]
    [Description("Sets the price area for the price forecast, as on the Settings page. An empty zone turns the forecast off. Needs the client's right to change Grubbling.")]
    public static Task<string> SetPriceForecastAsync(
        McpApi api,
        McpChanges changes,
        [Description("The price area, such as SE3. Left out or empty turns the forecast off.")] string? zone = null,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Changed the price forecast",
            () => api.PutAsync("api/prices/forecast", new { zone }, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "set_energy_settings", ReadOnly = false)]
    [Description("Saves what the home pays on top of the price sensor, the same as What you pay under Settings → Electricity price. Replaces all the settings, so read energy from get_home first and send it back whole with the changes. Needs the client's right to change Grubbling.")]
    public static Task<string> SetEnergySettingsAsync(
        McpApi api,
        McpChanges changes,
        [Description("The whole energy object as JSON, with the same fields as energy in get_home.")] string settings_json,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Changed the energy settings",
            () => SaveEnergyAsync(api, settings_json, cancellationToken),
            cancellationToken);
    }

    static async Task<string> SaveEnergyAsync(McpApi api, string settingsJson, CancellationToken ct)
    {
        try
        {
            var settings = JsonSerializer.Deserialize<JsonElement>(settingsJson);
            return await api.PutAsync("api/home/energy", settings, ct);
        }
        catch (JsonException)
        {
            return JsonSerializer.Serialize(new { mcpError = 400, answer = new { error = "settings_json is not valid JSON." } });
        }
    }

    [McpServerTool(Name = "dismiss_price_notice", ReadOnly = false)]
    [Description("Closes the price notice on Today, the same as the close button there. A notice that comes later stays. Needs the client's right to change Grubbling.")]
    public static Task<string> DismissPriceNoticeAsync(
        McpApi api,
        McpChanges changes,
        [Description("The notice id, from get_status (priceNotice).")] string id,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Dismissed the price notice",
            () => api.PostAsync($"api/prices/notice/{Uri.EscapeDataString(id)}/dismiss", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "set_price_online_lookup", ReadOnly = false)]
    [Description("Turns on or off reading the integration's documentation online when the AI learns a price recipe. Off by default on the page. Needs the client's right to change Grubbling.")]
    public static Task<string> SetPriceOnlineLookupAsync(
        McpApi api,
        McpChanges changes,
        [Description("True to allow the AI to read the integration's documentation online, false to forbid it.")] bool allow,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Changed the online lookup for prices",
            () => api.PutAsync("api/prices/online-lookup", new { allow }, cancellationToken),
            cancellationToken);
    }
}
