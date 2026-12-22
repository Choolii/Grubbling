using System.Globalization;
using System.Text.Json;

namespace Grubbling.Executor;

// The details under one action's log line: the service, the target and the planned time. Each one is written only when the
// action has it, so a notification with no device has no target.
public static class ActionDetails
{
    // The label of the temperature a call sets. The timeline reads it back, so it says "set Heat pump to 20 °C".
    public const string TemperatureLabel = "Temperature";

    public static List<LogDetail> Of(string service, string? entityId, string? planned)
    {
        var details = new List<LogDetail> { new("Service", service) };
        if (!string.IsNullOrWhiteSpace(entityId))
        {
            details.Add(new LogDetail("Target", entityId));
        }

        if (planned is not null)
        {
            details.Add(new LogDetail("Planned", planned));
        }

        return details;
    }

    // The temperature in the call's data, if it has one. A call that sets no temperature gives no detail.
    public static LogDetail[] SettingOf(Dictionary<string, JsonElement>? data)
    {
        if (data is null || !data.TryGetValue("temperature", out var value) || !value.TryGetDecimal(out var number))
        {
            return [];
        }

        return [new LogDetail(TemperatureLabel, $"{number.ToString("0.##", CultureInfo.InvariantCulture)} °C")];
    }
}
