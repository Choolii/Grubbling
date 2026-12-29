using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Grubbling.Settings;

// Everything here is for running as a Home Assistant add-on. Outside an add-on
// there is no supervisor token and no /data/options.json, so these do nothing.
public static class AddonOptions
{
    public const string DefaultPath = "/data/options.json";

    public const string SupervisorUrl = "http://supervisor/core";

    // Only the add-on has a folder that survives restarts and updates.
    public const string AddonDataDirectory = "/data";

    // Home Assistant sets this in the add-on's environment. Read it through IConfiguration.
    public const string SupervisorTokenKey = "SUPERVISOR_TOKEN";

    // The container's host name, which the Supervisor takes from the add-on's id.
    public const string HostNameKey = "HOSTNAME";

    const LogLevel DefaultLogLevel = LogLevel.Information;

    public static void ApplySupervisorConnection(GrubblingSettings settings, string? supervisorToken, string? hostName = null)
    {
        if (string.IsNullOrWhiteSpace(supervisorToken))
        {
            return;
        }

        settings.HomeAssistantUrl = SupervisorUrl;
        settings.HomeAssistantToken = supervisorToken;
        settings.DataDirectory = AddonDataDirectory;
        settings.OnlyIngress = true;

        if (!string.IsNullOrWhiteSpace(hostName))
        {
            settings.PanelPath = PanelPathOf(hostName);
        }
    }

    // The add-on's id depends on where it was installed from: local_grubbling for a local copy, and a code for the
    // repository followed by _grubbling otherwise. The host name is that id with "-" for "_".
    static string PanelPathOf(string hostName)
    {
        return "/" + hostName.Replace('-', '_');
    }

    public static LogLevel ReadLogLevel(string path = DefaultPath)
    {
        // Outside an add-on the file does not exist, so the default applies.
        if (!File.Exists(path))
        {
            return DefaultLogLevel;
        }

        return ParseLogLevel(File.ReadAllText(path), path);
    }

    // source is the file name, so errors say which options file is wrong.
    public static LogLevel ParseLogLevel(string json, string source)
    {
        using var document = ParseJson(json, source);

        if (!document.RootElement.TryGetProperty("log_level", out var value))
        {
            return DefaultLogLevel;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new InvalidOperationException($"log_level in {source} must be a string.");
        }

        var text = value.GetString()!;
        if (Enum.TryParse(text, ignoreCase: true, out LogLevel level) && Enum.IsDefined(level))
        {
            return level;
        }

        // Failing loudly beats quietly logging at the wrong level.
        throw new InvalidOperationException($"Unknown log_level '{text}' in {source}.");
    }

    // The dry-run switch comes from the add-on options. A missing or null option keeps the default, which is dry run on.
    public static void ApplyDryRunOption(GrubblingSettings settings, string path = DefaultPath)
    {
        // Outside an add-on the file does not exist, so the setting stays as it is.
        if (!File.Exists(path))
        {
            return;
        }

        ParseDryRunOption(settings, File.ReadAllText(path), path);
    }

    // source is the file name, so errors say which options file is wrong.
    public static void ParseDryRunOption(GrubblingSettings settings, string json, string source)
    {
        using var document = ParseJson(json, source);
        var root = RequireObject(document, source);

        if (!root.TryGetProperty("dry_run", out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return;
        }

        // Home Assistant writes booleans as true or false. A string such as "false" is refused rather than guessed at.
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new InvalidOperationException($"dry_run in {source} must be true or false.");
        }

        settings.DryRun = value.GetBoolean();
    }

    // Returns the root object, or throws naming the file. Reading a property from a non-object would fail with a vague message.
    internal static JsonElement RequireObject(JsonDocument document, string source)
    {
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException($"Add-on options file {source} must hold a JSON object.");
        }

        return root;
    }

    internal static JsonDocument ParseJson(string json, string source)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Add-on options file {source} is not valid JSON.", ex);
        }
    }
}
