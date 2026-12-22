using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Agents;
using Grubbling.HomeAssistant;
using Grubbling.Settings;

namespace Grubbling.Tests.Fakes;

// The real app with a fake home and a fake model, for the agents. The home answers each request from what the test set:
// the entities, their rooms, their history and the time zone. The model answers the replies the test gives it, in order.
// Tests move the clock through Time. The background loops are off, so a test runs an agent by calling the runner.
public sealed class AgentRig : IAsyncDisposable
{
    // 2026-11-06 06:30 in Stockholm is 05:30 UTC. Most tests start here, on a Friday morning.
    public static readonly DateTimeOffset MorningUtc = new(2026, 11, 6, 5, 30, 0, TimeSpan.Zero);

    readonly Dictionary<string, EntityState> states = new();

    readonly Dictionary<string, string> areas = new();

    readonly Dictionary<string, List<EntityState>> histories = new();

    // What Home Assistant lists as its services (the JSON of api/services), and whether that list fails to be read.
    string servicesJson = "[]";

    bool servicesFail;

    // Service calls that Home Assistant refuses, as "/api/services/notify/kitchen_tablet".
    readonly HashSet<string> failingPaths = [];

    public AgentRig(DateTimeOffset? nowUtc = null, Action<GrubblingSettings>? changeSettings = null)
    {
        Time = new ManualTimeProvider(nowUtc ?? MorningUtc);
        App = new GrubblingAppFactory(HttpStatusCode.OK, "[]")
        {
            Time = Time,
            ChangeSettings = changeSettings,
            HomeAnswer = AnswerHome
        };
    }

    public GrubblingAppFactory App { get; }

    public ManualTimeProvider Time { get; }

    public Dictionary<string, string> Areas => areas;

    public T Get<T>() where T : notnull
    {
        return App.Services.GetRequiredService<T>();
    }

    public AgentToolContext Context(Agent agent, bool testRun = false)
    {
        return new AgentToolContext(agent, Zone, "run0001", testRun, new Dictionary<string, string>(areas));
    }

    public static TimeZoneInfo Zone => TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    public IAgentTool Tool(string name)
    {
        return Get<AgentToolbox>().Find(name) ?? throw new InvalidOperationException($"No tool named {name}.");
    }

    // Sets what an entity reports now. Attributes are typed values, such as "unit_of_measurement" or "temperature".
    public void SetEntity(string entityId, string state, DateTimeOffset? changedUtc = null, params (string Key, object Value)[] attributes)
    {
        var values = new Dictionary<string, JsonElement>();
        foreach (var (key, value) in attributes)
        {
            values[key] = JsonSerializer.SerializeToElement(value);
        }

        states[entityId] = new EntityState
        {
            EntityId = entityId,
            State = state,
            Attributes = values,
            LastChanged = changedUtc ?? MorningUtc.AddHours(-1),
            LastUpdated = changedUtc ?? MorningUtc.AddHours(-1)
        };
    }

    public void RemoveEntity(string entityId)
    {
        states.Remove(entityId);
    }

    public void SetServices(string json)
    {
        servicesJson = json;
    }

    // Home Assistant refuses the list of services, as when it is down.
    public void FailServices()
    {
        servicesFail = true;
    }

    // Home Assistant refuses this one service call, such as "/api/services/notify/kitchen_tablet".
    public void FailCall(string path)
    {
        failingPaths.Add(path);
    }

    public void SetArea(string entityId, string area)
    {
        areas[entityId] = area;
    }

    // The history of one entity, as changes in time order. The fake answers the same history for any period.
    public void SetHistory(string entityId, params (DateTimeOffset At, string State)[] changes)
    {
        histories[entityId] = changes
            .Select(change => new EntityState { EntityId = entityId, State = change.State, LastChanged = change.At, LastUpdated = change.At })
            .ToList();
    }

    // The model's replies to the next calls, in order. The last one repeats when the calls go on.
    public void Replies(params string[] replies)
    {
        App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, replies);
    }

    // A model that answers with a failure, such as a server that refuses the call.
    public void ReplyWithStatus(HttpStatusCode status, string body)
    {
        App.LlmRoutes[FakeLlm.Path] = new FakeRoute(status, body);
    }

    // The messages sent in the last call to the model, parsed. The tests read the tool answers the model was given.
    public JsonElement LastRequest()
    {
        using var document = JsonDocument.Parse(App.LlmHandler.Body);
        return document.RootElement.Clone();
    }

    public async Task SaveAgentAsync(Agent agent)
    {
        await Get<AgentStore>().SaveAsync(agent);
    }

    // An agent that may see the whole home, with the given tools. Tests change what they need before saving it.
    public static Agent WholeHomeAgent(params string[] tools)
    {
        return new Agent
        {
            Name = "Sauna watch",
            Mission = "Watch the sauna heater and say if it behaves strangely.",
            Scope = new AgentScope { WholeHome = true },
            Tools = tools.ToList()
        };
    }

    (HttpStatusCode Status, string Body) AnswerHome(FakeHttpHandler request)
    {
        var path = request.Path;

        if (failingPaths.Contains(path))
        {
            return (HttpStatusCode.InternalServerError, "{\"message\":\"The device is offline.\"}");
        }

        if (path == "/api/config")
        {
            return (HttpStatusCode.OK, "{\"time_zone\":\"Europe/Stockholm\"}");
        }

        if (path == "/api/template")
        {
            return (HttpStatusCode.OK, TemplateAnswer(request.Body));
        }

        if (path == "/api/services")
        {
            return servicesFail
                ? (HttpStatusCode.InternalServerError, "{\"message\":\"Home Assistant is down.\"}")
                : (HttpStatusCode.OK, servicesJson);
        }

        if (path == "/api/states")
        {
            return (HttpStatusCode.OK, JsonSerializer.Serialize(states.Values));
        }

        if (path.StartsWith("/api/states/", StringComparison.Ordinal))
        {
            var id = Uri.UnescapeDataString(path["/api/states/".Length..]);
            return states.TryGetValue(id, out var state)
                ? (HttpStatusCode.OK, JsonSerializer.Serialize(state))
                : (HttpStatusCode.NotFound, "{\"message\":\"Entity not found.\"}");
        }

        if (path.StartsWith("/api/history/period/", StringComparison.Ordinal))
        {
            return HistoryAnswer(request.Query);
        }

        return (HttpStatusCode.OK, "[]");
    }

    // The registry asks for the entities of one domain, and for the devices. This home has no devices, so the device list is
    // empty. Any other template is the area list.
    string TemplateAnswer(string template)
    {
        if (template.Contains("device_id(s.entity_id)", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        var domain = Regex.Match(template, @"states\.([a-z0-9_]+)");
        if (domain.Success)
        {
            return PlaceLines(domain.Groups[1].Value);
        }

        return AreaLines();
    }

    // One line per entity of the domain: its id, its area and its device, which is none here.
    string PlaceLines(string domain)
    {
        var lines = new List<string>();
        foreach (var state in states.Values.Where(state => state.Domain == domain))
        {
            lines.Add(JsonSerializer.Serialize(new string?[] { state.EntityId, areas.GetValueOrDefault(state.EntityId), null }));
        }

        return string.Join("\n", lines);
    }

    // One JSON pair per line, as the area template prints them: ["entity_id","Area"].
    string AreaLines()
    {
        return string.Join("\n", areas.Select(pair => JsonSerializer.Serialize(new[] { pair.Key, pair.Value })));
    }

    // Home Assistant answers with one list per entity named in the query, which may name several with commas. Like
    // Home Assistant, it refuses a query that names none.
    (HttpStatusCode Status, string Body) HistoryAnswer(string query)
    {
        var names = query
            .TrimStart('?')
            .Split('&')
            .FirstOrDefault(part => part.StartsWith("filter_entity_id=", StringComparison.Ordinal))?
            .Split('=')[1];

        if (names is null)
        {
            return (HttpStatusCode.BadRequest, "{\"message\":\"filter_entity_id is missing\"}");
        }

        var groups = Uri.UnescapeDataString(names)
            .Split(',')
            .Where(histories.ContainsKey)
            .Select(id => histories[id])
            .ToList();

        return (HttpStatusCode.OK, JsonSerializer.Serialize(groups));
    }

    public async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
    }
}
