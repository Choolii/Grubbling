using Microsoft.Extensions.Configuration;
using Grubbling.Disk;

namespace Grubbling.Settings;

// Inside the add-on, the supervisor connection deliberately overrides appsettings and env vars.
public sealed class GrubblingSettings
{
    public string HomeAssistantUrl { get; set; } = string.Empty;

    public string HomeAssistantToken { get; set; } = string.Empty;

    // Where Grubbling keeps its files. The add-on points this at its persistent /data folder.
    public string DataDirectory { get; set; } = "data";

    // The AI providers are set up in the panel. These three only seed the first provider on a fresh install, when a
    // developer or a test names them (see ProviderStore.SeedFromSettingsAsync). Blank means nothing is seeded.
    public string LlmBaseUrl { get; set; } = string.Empty;

    public string LlmApiKey { get; set; } = string.Empty;

    public string LlmModel { get; set; } = string.Empty;

    // Early versions only log what they would do. Turn it off once the user has seen the log and trusts it.
    public bool DryRun { get; set; } = true;

    // Turns the background loops (events, rules, planned actions) off. Tests set it to false so they call the executor directly.
    public bool ExecutorEnabled { get; set; } = true;

    // True in the add-on: only Home Assistant's ingress may open the page and its API (see PageGuard). Outside an add-on
    // there is no ingress, so a developer opens the page directly.
    public bool OnlyIngress { get; set; }

    // Where Home Assistant shows the Grubbling page, which a tap on a notification opens. The add-on reads it from its own
    // host name (see AddonOptions).
    public string PanelPath { get; set; } = "/local_grubbling";

    // The most the AI may cost in one UTC day, in the currency of the models' prices. Null means no limit (see AiLimit).
    public decimal? AiDailyLimit { get; set; }

    // The notify service that hears about problems, such as notify.mobile_app_pixel. Null sends nothing (see ProblemNotifier).
    public string? ProblemNotifyService { get; set; }

    // InfluxDB, read by the storage tool when the home keeps its history there too. Blank means there is none.
    public InfluxSettings Influx { get; set; } = new();

    public static GrubblingSettings Load(IConfiguration configuration)
    {
        var settings = configuration.GetSection("Grubbling").Get<GrubblingSettings>() ?? new GrubblingSettings();

        AddonOptions.ApplySupervisorConnection(
            settings, configuration[AddonOptions.SupervisorTokenKey], configuration[AddonOptions.HostNameKey]);

        return settings;
    }
}
