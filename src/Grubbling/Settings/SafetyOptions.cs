using System.Text.Json;
using Grubbling.Agents;

namespace Grubbling.Settings;

// The add-on options that keep Grubbling within bounds: who may open the API, what the AI may cost in a day, and who hears
// about problems. A wrong value stops the start, because a guard that is silently off is worse than no start.
public static class SafetyOptions
{
    public static void Apply(GrubblingSettings settings, string path = AddonOptions.DefaultPath)
    {
        // Outside an add-on the file does not exist, so the settings stay as they are.
        if (!File.Exists(path))
        {
            return;
        }

        Parse(settings, File.ReadAllText(path), path);
    }

    // source is the file name, so errors say which options file is wrong.
    public static void Parse(GrubblingSettings settings, string json, string source)
    {
        using var document = AddonOptions.ParseJson(json, source);
        var root = AddonOptions.RequireObject(document, source);

        if (ReadDirectApi(root, source))
        {
            settings.OnlyIngress = false;
        }

        settings.AiDailyLimit = ReadDailyLimit(root, source);
        settings.ProblemNotifyService = ReadNotifyService(root, source);
    }

    static bool ReadDirectApi(JsonElement root, string source)
    {
        if (!TryRead(root, "direct_api", out var value))
        {
            return false;
        }

        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new InvalidOperationException($"direct_api in {source} must be true or false.");
        }

        return value.GetBoolean();
    }

    static decimal? ReadDailyLimit(JsonElement root, string source)
    {
        if (!TryRead(root, "ai_daily_limit", out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var limit) || limit <= 0)
        {
            throw new InvalidOperationException($"ai_daily_limit in {source} must be a number above zero. Leave it out for no limit.");
        }

        return limit;
    }

    static string? ReadNotifyService(JsonElement root, string source)
    {
        if (!TryRead(root, "problem_notify_service", out var value))
        {
            return null;
        }

        var service = value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : null;
        if (service is { Length: 0 })
        {
            return null;
        }

        if (service is null || !NotifyTargets.IsTarget(service))
        {
            throw new InvalidOperationException($"problem_notify_service in {source} must be a notify service, such as notify.mobile_app_pixel.");
        }

        return service;
    }

    // False when the option is missing or null, which both mean that the user did not set it.
    static bool TryRead(JsonElement root, string name, out JsonElement value)
    {
        return root.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;
    }
}
