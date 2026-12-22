using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Grubbling.Tests.Fakes;

// A fake Home Assistant with a Nord Pool price sensor and the official integration's service. The service answers the way
// the real one does: a map from area to a list of { start, end, price }, with the prices in MWh. Use it as the factory's
// HomeAnswer, so the calls the price feed makes are all answered here.
public sealed class NordPoolFake
{
    public const string Sensor = "sensor.nordpool_kwh_se3_sek_3_10_025";
    public const string ConfigEntry = "nordpool-entry-1";

    // The prices of each local day, in MWh, one per hour from midnight.
    public Dictionary<string, decimal[]> PricesByDate { get; } = new();

    // The integration domain the sensor reports. A domain with a character that is not allowed tests the lookup's guard.
    public string IntegrationDomain { get; init; } = "nordpool";

    // The days whose service call fails, as Home Assistant does when the prices are not out yet.
    public HashSet<string> FailingDates { get; } = new();

    // How many times the service was called for each day.
    public Dictionary<string, int> ServiceCalls { get; } = new();

    // When true, the call that finds the config entry fails, as it does when Home Assistant cannot be reached.
    public bool TemplateFails { get; set; }

    // What the sensor reports now, in SEK per kWh.
    public string SensorState { get; set; } = "0.90";

    public (HttpStatusCode Status, string Body) Answer(FakeHttpHandler request)
    {
        return request.Path switch
        {
            "/api/config" => Ok("{\"time_zone\":\"Europe/Stockholm\"}"),
            "/api/states" => Ok("[" + SensorJson() + "]"),
            "/api/states/" + Sensor => Ok(SensorJson()),
            "/api/template" => Template(request.Body),
            "/api/services" => Ok(ServicesJson),
            "/api/services/nordpool/get_prices_for_date" => ServiceCall(request.Body),
            _ => (HttpStatusCode.NotFound, "{}")
        };
    }

    // The integration's domain for the sensor's template, and the config entry for the config id template.
    (HttpStatusCode, string) Template(string body)
    {
        if (TemplateFails)
        {
            return (HttpStatusCode.InternalServerError, "{}");
        }

        if (body.Contains("config_entry_attr", StringComparison.Ordinal))
        {
            return Ok(IntegrationDomain);
        }

        return Ok(body.Contains("config_entry_id", StringComparison.Ordinal) ? ConfigEntry : string.Empty);
    }

    // Counts the call, then answers it: a failure for the failing days, otherwise the day's prices in the answer format.
    (HttpStatusCode, string) ServiceCall(string body)
    {
        using var document = JsonDocument.Parse(body);
        var date = document.RootElement.GetProperty("date").GetString() ?? string.Empty;
        ServiceCalls[date] = ServiceCalls.GetValueOrDefault(date) + 1;

        if (FailingDates.Contains(date))
        {
            return (HttpStatusCode.BadRequest, "{\"message\":\"Prices are not out yet.\"}");
        }

        return Ok("{\"changed_states\":[],\"service_response\":" + DayAnswer(date) + "}");
    }

    string SensorJson()
    {
        return JsonSerializer.Serialize(new
        {
            entity_id = Sensor,
            state = SensorState,
            attributes = new { friendly_name = "Nord Pool SE3", unit_of_measurement = "SEK/kWh" }
        });
    }

    // What api/services lists: the Nord Pool service with a response and its fields, and a light service without one.
    const string ServicesJson = """
        [
          { "domain": "nordpool", "services": { "get_prices_for_date": { "fields": { "config_entry": {}, "date": {}, "areas": {}, "currency": {} }, "response": { "optional": false } } } },
          { "domain": "light", "services": { "turn_on": { "fields": {} } } }
        ]
        """;

    // The area SE3 of the given day. A day without prices is an empty list, as the real service gives before publication.
    string DayAnswer(string date)
    {
        var answer = new StringBuilder("{\"SE3\":[");
        if (PricesByDate.TryGetValue(date, out var prices))
        {
            for (var hour = 0; hour < prices.Length; hour++)
            {
                if (hour > 0)
                {
                    answer.Append(',');
                }

                answer.Append(Slot(date, hour, prices[hour]));
            }
        }

        answer.Append("]}");
        return answer.ToString();
    }

    // November days are on winter time, one hour ahead of UTC.
    static string Slot(string date, int hour, decimal price)
    {
        var start = DateTime.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddHours(hour);
        var end = start.AddHours(1);
        var startText = start.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "+01:00";
        var endText = end.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "+01:00";
        return $"{{\"start\":\"{startText}\",\"end\":\"{endText}\",\"price\":{price.ToString(CultureInfo.InvariantCulture)}}}";
    }

    static (HttpStatusCode, string) Ok(string body)
    {
        return (HttpStatusCode.OK, body);
    }
}
