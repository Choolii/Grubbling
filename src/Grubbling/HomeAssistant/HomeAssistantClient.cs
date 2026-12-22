using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Grubbling.Settings;

namespace Grubbling.HomeAssistant;

public sealed partial class HomeAssistantClient(HttpClient http, GrubblingSettings settings)
{
    // Error bodies can be long HTML pages. Keep enough to explain the failure, no more.
    const int MaxErrorBodyLength = 500;

    // An area line that fails to parse is shown in the error. Long enough to see the problem, short enough to read.
    const int MaxErrorLineLength = 200;

    // The text Home Assistant answers with when an automation config does not exist.
    const string HomeAssistantNotFound = "Resource not found";

    // The REST API has no areas endpoint, so the template lists every entity that has an area.
    // One JSON pair per line: ["entity_id","Area name"].
    const string AreaTemplate = """
        {% for s in states %}{% set a = area_name(s.entity_id) %}{% if a %}{{ [s.entity_id, a] | tojson }}
        {% endif %}{% endfor %}
        """;

    public Task<List<EntityState>> GetStatesAsync(CancellationToken ct = default)
    {
        return SendJsonAsync<List<EntityState>>(HttpMethod.Get, "api/states", null, ct);
    }

    public Task<EntityState> GetStateAsync(string entityId, CancellationToken ct = default)
    {
        var path = $"api/states/{Uri.EscapeDataString(entityId)}";
        return SendJsonAsync<EntityState>(HttpMethod.Get, path, null, ct);
    }

    // The state changes of one entity in a time range, oldest first. The planner reads the running time from these.
    // The recorder must be on for this, so an empty list can also mean "no history was recorded".
    // The reply is one list per entity. Minimal responses only name the entity in the first state, so the id is set
    // from the request instead.
    // withAttributes keeps each state's attributes, which a water tank's own temperature is read from. It asks for the full
    // reply, because the minimal one may leave the attributes out of most states. Other callers keep the small reply.
    public async Task<List<EntityState>> GetHistoryAsync(
        string entityId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken ct = default,
        bool withAttributes = false)
    {
        var from = Uri.EscapeDataString(IsoUtc(fromUtc));
        var to = Uri.EscapeDataString(IsoUtc(toUtc));
        var id = Uri.EscapeDataString(entityId);
        var reply = withAttributes ? string.Empty : "&minimal_response&no_attributes";
        var path = $"api/history/period/{from}?filter_entity_id={id}&end_time={to}{reply}";

        // A null reply means there is no history, the same as an empty list. It is not an error.
        using var response = await SendRawAsync(HttpMethod.Get, path, null, ct);
        var groups = await response.Content.ReadFromJsonAsync<List<List<EntityState>>>(ct) ?? [];

        return groups
            .Where(group => group is not null)
            .SelectMany(group => group)
            .Select(state => state with { EntityId = entityId })
            .ToList();
    }

    // Home Assistant reads times in ISO 8601. The UTC form with a Z has no "+" to escape, and no extra digits.
    static string IsoUtc(DateTimeOffset time)
    {
        return time.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    // Rule times are local Home Assistant time, so the AI needs the same zone to know what "now" is.
    public async Task<string?> GetTimeZoneAsync(CancellationToken ct = default)
    {
        var config = await SendJsonAsync<HomeConfig>(HttpMethod.Get, "api/config", null, ct);
        return config.TimeZone;
    }

    // Areas are not on the state objects, so they come from the template above.
    // /api/template answers with plain text (the rendered template), so the body is read as text.
    // The old template rebuilt one growing dictionary on every loop turn. That is O(n²) and hard to read,
    // so the template now prints one pair per line and each line is parsed on its own.
    public async Task<Dictionary<string, string>> GetEntityAreasAsync(CancellationToken ct = default)
    {
        using var response = await SendRawAsync(HttpMethod.Post, "api/template", new { template = AreaTemplate }, ct);

        var text = await response.Content.ReadAsStringAsync(ct);
        return ParseAreaLines(text);
    }

    static Dictionary<string, string> ParseAreaLines(string text)
    {
        var areas = new Dictionary<string, string>();

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var pair = ParseAreaLine(line);
            areas[pair[0]] = pair[1];
        }

        return areas;
    }

    static string[] ParseAreaLine(string line)
    {
        string[]? pair;
        try
        {
            pair = JsonSerializer.Deserialize<string[]>(line);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Home Assistant sent an area line that is not JSON: {Shorten(line)}", ex);
        }

        if (pair is not { Length: 2 })
        {
            throw new InvalidOperationException($"Home Assistant sent an area line that is not an entity and area pair: {Shorten(line)}");
        }

        return pair;
    }

    static string Truncate(string body)
    {
        return body.Length > MaxErrorBodyLength ? body[..MaxErrorBodyLength] : body;
    }

    static string Shorten(string line)
    {
        if (line.Length <= MaxErrorLineLength)
        {
            return line;
        }

        return line[..MaxErrorLineLength] + "...";
    }

    public async Task CallServiceAsync(string domain, string service, object? data = null, CancellationToken ct = default)
    {
        // Some services return an empty body, so this reads nothing and only checks the status.
        // Home Assistant still wants a JSON body, even when the service takes no data.
        var path = $"api/services/{Uri.EscapeDataString(domain)}/{Uri.EscapeDataString(service)}";
        using var response = await SendRawAsync(HttpMethod.Post, path, data ?? new { }, ct);
    }

    // The config of one automation, or null when Home Assistant has no automation with this id. Only Home Assistant's own
    // "Resource not found" answer means missing. Any other 404 (a proxy, or Home Assistant still starting) is an error, so
    // it is not taken for a deleted automation.
    public async Task<JsonObject?> GetAutomationConfigAsync(string id, CancellationToken ct = default)
    {
        using var response = await SendRawAsync(HttpMethod.Get, AutomationConfigPath(id), null, ct, HttpStatusCode.NotFound);
        if (response.StatusCode != HttpStatusCode.NotFound)
        {
            return await response.Content.ReadFromJsonAsync<JsonObject>(ct);
        }

        var body = await response.Content.ReadAsStringAsync(ct);
        if (body.Contains(HomeAssistantNotFound, StringComparison.Ordinal))
        {
            return null;
        }

        throw new HttpRequestException(
            $"Home Assistant GET {AutomationConfigPath(id)} failed with status 404: {Truncate(body)}",
            null,
            HttpStatusCode.NotFound);
    }

    // Home Assistant saves the automation and reloads the automations itself, so its short answer is not read.
    public async Task SaveAutomationConfigAsync(string id, JsonObject config, CancellationToken ct = default)
    {
        using var response = await SendRawAsync(HttpMethod.Post, AutomationConfigPath(id), config, ct);
    }

    // Home Assistant answers 400 ("Resource not found") when the automation is already gone, not 404, so both mean
    // done here. A delete that fails for another reason is still an error.
    public async Task DeleteAutomationConfigAsync(string id, CancellationToken ct = default)
    {
        using var response = await SendRawAsync(
            HttpMethod.Delete,
            AutomationConfigPath(id),
            null,
            ct,
            HttpStatusCode.NotFound,
            HttpStatusCode.BadRequest);
    }

    // The same base as every other call (the supervisor's /core in the add-on), so only the path is named here.
    static string AutomationConfigPath(string id)
    {
        return $"api/config/automation/config/{Uri.EscapeDataString(id)}";
    }

    async Task<T> SendJsonAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var response = await SendRawAsync(method, path, body, ct);

        var result = await response.Content.ReadFromJsonAsync<T>(ct);
        return result ?? throw new InvalidOperationException($"Home Assistant sent an empty body for {method} {path}.");
    }

    // The caller disposes the returned response. A status passed as notAnError is returned like a success, so the
    // caller can read it. Some answers are normal results, such as a 404 for an automation that is not there.
    async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string path, object? body, CancellationToken ct, params HttpStatusCode[] notAnError)
    {
        RequireSettings();

        using var request = new HttpRequestMessage(method, BuildUri(path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.HomeAssistantToken);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        var response = await http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode || notAnError.Contains(response.StatusCode))
        {
            return response;
        }

        var error = await BuildErrorAsync(response, method, path, ct);
        response.Dispose();
        throw error;
    }

    Uri BuildUri(string path)
    {
        var baseUrl = settings.HomeAssistantUrl.TrimEnd('/');
        return new Uri($"{baseUrl}/{path}");
    }

    void RequireSettings()
    {
        if (string.IsNullOrWhiteSpace(settings.HomeAssistantUrl))
        {
            throw new InvalidOperationException("Home Assistant URL is not set. Set Grubbling:HomeAssistantUrl.");
        }

        if (string.IsNullOrWhiteSpace(settings.HomeAssistantToken))
        {
            throw new InvalidOperationException("Home Assistant token is not set. Set Grubbling:HomeAssistantToken.");
        }
    }

    static async Task<HttpRequestException> BuildErrorAsync(HttpResponseMessage response, HttpMethod method, string path, CancellationToken ct)
    {
        // The body usually says why (bad token, unknown entity). Keep the start of it in the message.
        var body = await response.Content.ReadAsStringAsync(ct);
        if (body.Length > MaxErrorBodyLength)
        {
            body = body[..MaxErrorBodyLength];
        }

        return new HttpRequestException(
            $"Home Assistant {method} {path} failed with status {(int)response.StatusCode}: {body}",
            null,
            response.StatusCode);
    }
}
