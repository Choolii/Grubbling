using System.Text.Json;
using Grubbling.Settings;

namespace Grubbling.Disk;

// Where Grubbling reads InfluxDB, when the home sends its history there too. Blank Url means there is no InfluxDB.
// Grubbling only reads: it never writes to or deletes from InfluxDB.
public sealed class InfluxSettings
{
    public string Url { get; set; } = string.Empty;

    // The database Home Assistant's influxdb integration writes to. "homeassistant" is its default.
    public string Database { get; set; } = "homeassistant";

    // InfluxDB 1.x logs in with a user name and a password.
    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    // InfluxDB 2.x uses a token instead, through its 1.x compatible API.
    public string Token { get; set; } = string.Empty;

    public bool IsSet => !string.IsNullOrWhiteSpace(Url);

    // The influx_* add-on options. An option that is missing or blank keeps what the settings already had.
    public static void ApplyAddonOptions(GrubblingSettings settings, string path = AddonOptions.DefaultPath)
    {
        // Outside an add-on the file does not exist, so the settings stay as they are.
        if (!File.Exists(path))
        {
            return;
        }

        ParseAddonOptions(settings.Influx, File.ReadAllText(path));
    }

    public static void ParseAddonOptions(InfluxSettings influx, string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        influx.Url = Read(root, "influx_url") ?? influx.Url;
        influx.Database = Read(root, "influx_database") ?? influx.Database;
        influx.Username = Read(root, "influx_username") ?? influx.Username;
        influx.Password = Read(root, "influx_password") ?? influx.Password;
        influx.Token = Read(root, "influx_token") ?? influx.Token;
    }

    static string? Read(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString()!.Trim();
        return text.Length == 0 ? null : text;
    }
}
