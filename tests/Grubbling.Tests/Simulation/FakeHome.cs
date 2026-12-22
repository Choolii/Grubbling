using System.Globalization;
using System.Net;
using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.Tests.Fakes;

namespace Grubbling.Tests.Simulation;

// A Home Assistant that remembers. It answers the calls the planner and the executor make, and keeps every state change
// with the time it happened on the simulated clock. The devices are switches, heat pumps and temperature sensors, and the price sensor comes from the
// scenario. The answers are JSON in the shape HomeAssistantClient reads.
public sealed class FakeHome(TimeProvider time, PriceScenario prices)
{
    const string HistoryPath = "/api/history/period/";
    const string ServicesPath = "/api/services/";
    const string StatePath = "/api/states/";

    readonly Dictionary<string, List<EntityState>> history = [];
    readonly Dictionary<string, Dictionary<string, object>> attributes = [];
    readonly List<ServiceCall> calls = [];

    // Every service call the home received, oldest first.
    public IReadOnlyList<ServiceCall> Calls => calls;

    // Adds a switch that is off. Its first entry is its state at the start of the simulation.
    public void AddSwitch(string entityId)
    {
        history[entityId] = [new EntityState { EntityId = entityId, State = "off", LastChanged = time.GetUtcNow() }];
    }

    // Adds a heat pump that heats to this setting.
    public void AddHeatPump(string entityId, decimal setting)
    {
        history[entityId] = [new EntityState { EntityId = entityId, State = "heat", LastChanged = time.GetUtcNow() }];
        attributes[entityId] = new() { ["temperature"] = setting, ["min_temp"] = 5, ["max_temp"] = 30 };
    }

    public decimal SettingOf(string entityId)
    {
        return (decimal)attributes[entityId]["temperature"];
    }

    // Adds a temperature sensor, or changes what it shows.
    public void SetTemperature(string entityId, string value)
    {
        history[entityId] = [new EntityState { EntityId = entityId, State = value, LastChanged = time.GetUtcNow() }];
        attributes[entityId] = new() { ["device_class"] = "temperature", ["unit_of_measurement"] = "°C" };
    }

    public string StateOf(string entityId)
    {
        return history[entityId][^1].State;
    }

    // Every state change of one switch, oldest first. The first entry is the state the simulation started with.
    public List<EntityState> History(string entityId)
    {
        return history[entityId].ToList();
    }

    // Answers one request. Only the calls the planner and the executor make are known. Anything else is not found.
    public (HttpStatusCode Status, string Body) Answer(FakeHttpHandler request)
    {
        if (request.Method == "GET")
        {
            return Read(request.Path, request.Query);
        }

        if (request.Method == "POST" && request.Path.StartsWith(ServicesPath, StringComparison.Ordinal))
        {
            return CallService(request.Path[ServicesPath.Length..], request.Body);
        }

        return NotFound();
    }

    (HttpStatusCode Status, string Body) Read(string path, string query)
    {
        if (path == "/api/config")
        {
            return Ok(JsonSerializer.Serialize(new { time_zone = SimulationClock.ZoneId }));
        }

        if (path == "/api/states")
        {
            return Ok(JsonSerializer.Serialize(AllStates()));
        }

        if (path.StartsWith(StatePath, StringComparison.Ordinal))
        {
            return OneState(path[StatePath.Length..]);
        }

        if (path.StartsWith(HistoryPath, StringComparison.Ordinal))
        {
            return HistoryOf(path[HistoryPath.Length..], query);
        }

        return NotFound();
    }

    (HttpStatusCode Status, string Body) OneState(string entityId)
    {
        if (entityId == PriceScenario.SensorId)
        {
            return Ok(JsonSerializer.Serialize(prices.SensorState(time.GetUtcNow())));
        }

        if (!history.ContainsKey(entityId))
        {
            return NotFound();
        }

        return Ok(JsonSerializer.Serialize(DeviceState(entityId, history[entityId][^1])));
    }

    List<object> AllStates()
    {
        var states = history
            .Select(pair => DeviceState(pair.Key, pair.Value[^1]))
            .Cast<object>()
            .ToList();

        states.Add(prices.SensorState(time.GetUtcNow()));
        return states;
    }

    // The history call names its span in the path (the start) and the query (the end). The answer is one list per
    // entity, as Home Assistant gives it, with the state in effect at the start first. Home Assistant cuts that first
    // entry to the start of the query, so it reads as starting there. This fake keeps its real time, which is earlier.
    // It does not matter here: RunPeriods.HoursIn clips every period to the span it is asked about, so the hours are the
    // same either way.
    (HttpStatusCode Status, string Body) HistoryOf(string fromText, string query)
    {
        var entityId = QueryValue(query, "filter_entity_id");
        if (entityId is null || !history.ContainsKey(entityId))
        {
            return Ok("[]");
        }

        var from = ParseTime(Uri.UnescapeDataString(fromText));
        var endText = QueryValue(query, "end_time");
        var end = endText is null ? time.GetUtcNow() : ParseTime(endText);

        return Ok(JsonSerializer.Serialize(new[] { StateSpan(history[entityId], from, end) }));
    }

    // Every change inside the span, and the state that was already in effect when it began.
    static List<object> StateSpan(List<EntityState> entries, DateTimeOffset from, DateTimeOffset end)
    {
        var span = new List<object>();

        var inEffect = entries.LastOrDefault(entry => entry.LastChanged < from);
        if (inEffect is not null)
        {
            span.Add(MinimalState(inEffect));
        }

        foreach (var entry in entries.Where(entry => entry.LastChanged >= from && entry.LastChanged <= end))
        {
            span.Add(MinimalState(entry));
        }

        return span;
    }

    // Only the services the executor and the adjustments call are known. Any other service is refused, so a new one fails loudly.
    (HttpStatusCode Status, string Body) CallService(string servicePath, string body)
    {
        var service = servicePath.Replace('/', '.');
        var entityId = EntityIdOf(body);
        if (service == "climate.set_temperature" && entityId is not null && attributes.ContainsKey(entityId))
        {
            return SetSetting(service, entityId, body);
        }

        var newState = NewStateFor(service);

        if (newState is null || entityId is null || !history.ContainsKey(entityId))
        {
            return (HttpStatusCode.BadRequest, "{\"message\":\"Unknown service or entity.\"}");
        }

        calls.Add(new ServiceCall(time.GetUtcNow(), service, entityId));
        SetState(entityId, newState);
        return Ok("[]");
    }

    (HttpStatusCode Status, string Body) SetSetting(string service, string entityId, string body)
    {
        using var document = JsonDocument.Parse(body);
        attributes[entityId]["temperature"] = document.RootElement.GetProperty("temperature").GetDecimal();
        calls.Add(new ServiceCall(time.GetUtcNow(), service, entityId));
        return Ok("[]");
    }

    // A person switches the device by hand. Home Assistant records the change, but Grubbling never calls the service. The
    // change is returned, so the executor can be shown it as Home Assistant's state-change event would show it.
    public StateChange ChangeByHand(string entityId, string state)
    {
        var before = history[entityId][^1];
        SetState(entityId, state);
        return new StateChange(entityId, before, history[entityId][^1], string.Empty);
    }

    // A state change is kept only when the state really changes, as Home Assistant keeps only changes in its history.
    void SetState(string entityId, string state)
    {
        if (StateOf(entityId) == state)
        {
            return;
        }

        history[entityId].Add(new EntityState { EntityId = entityId, State = state, LastChanged = time.GetUtcNow() });
    }

    static string? NewStateFor(string service)
    {
        return service switch
        {
            "switch.turn_on" => "on",
            "switch.turn_off" => "off",
            _ => null
        };
    }

    static string? EntityIdOf(string body)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty("entity_id", out var value) ? value.GetString() : null;
    }

    // The value of one query parameter, unescaped, or null when the query does not have it.
    static string? QueryValue(string query, string name)
    {
        foreach (var pair in query.TrimStart('?').Split('&'))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && parts[0] == name)
            {
                return Uri.UnescapeDataString(parts[1]);
            }
        }

        return null;
    }

    static DateTimeOffset ParseTime(string text)
    {
        return DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
    }

    object DeviceState(string entityId, EntityState current)
    {
        var shown = new Dictionary<string, object>(attributes.GetValueOrDefault(entityId) ?? []) { ["friendly_name"] = entityId };
        return new
        {
            entity_id = entityId,
            state = current.State,
            attributes = shown,
            last_changed = current.LastChanged
        };
    }

    static object MinimalState(EntityState entry)
    {
        return new { state = entry.State, last_changed = entry.LastChanged };
    }

    static (HttpStatusCode, string) Ok(string body)
    {
        return (HttpStatusCode.OK, body);
    }

    static (HttpStatusCode, string) NotFound()
    {
        return (HttpStatusCode.NotFound, "{\"message\":\"Entity not found.\"}");
    }

    // One service call the home received: when, which service, and which entity it named.
    public sealed record ServiceCall(DateTimeOffset AtUtc, string Service, string EntityId);
}
