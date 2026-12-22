using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Grubbling.HomeAssistant;

// The calls the price feed and the Settings page make on top of the basic reads: templates that ask Home Assistant about
// a sensor, the list of services, and a service call that returns its answer. Kept apart so the main client stays short.
public sealed partial class HomeAssistantClient
{
    // Home Assistant answers 404 for an unknown entity. That means "no", not a failure.
    // Any other error is real, so it is not caught here and reaches the caller.
    public async Task<bool> EntityExistsAsync(string entityId, CancellationToken ct = default)
    {
        try
        {
            await GetStateAsync(entityId, ct);
            return true;
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    // Renders a template in Home Assistant. The variables are given to the template engine, so an entity id is never
    // pasted into the template text.
    public async Task<string> RenderTemplateAsync(string template, object variables, CancellationToken ct = default)
    {
        using var response = await SendRawAsync(HttpMethod.Post, "api/template", new { template, variables }, ct);
        return await response.Content.ReadAsStringAsync(ct);
    }

    // The config entry that owns the entity, the id that {config_entry} stands for. Null when the entity has none,
    // such as a template sensor.
    public async Task<string?> GetConfigEntryIdAsync(string entityId, CancellationToken ct = default)
    {
        const string template = "{{ config_entry_id(entity_id) or '' }}";
        var text = await RenderTemplateAsync(template, new { entity_id = entityId }, ct);
        return text.Trim().Length == 0 ? null : text.Trim();
    }

    // The integration that owns the entity, such as nordpool. Null when the entity has no config entry.
    public async Task<string?> GetIntegrationDomainAsync(string entityId, CancellationToken ct = default)
    {
        const string template = "{% set entry = config_entry_id(entity_id) %}{% if entry %}{{ config_entry_attr(entry, 'domain') }}{% endif %}";
        var text = await RenderTemplateAsync(template, new { entity_id = entityId }, ct);
        return text.Trim().Length == 0 ? null : text.Trim();
    }

    // Every service Home Assistant knows, one entry per domain. A service that answers with a response has a "response" entry.
    public Task<JsonElement> GetServicesAsync(CancellationToken ct = default)
    {
        return SendJsonAsync<JsonElement>(HttpMethod.Get, "api/services", null, ct);
    }

    // The notify services by their full name, such as notify.mobile_app_pixel, sorted. These are the places a notification can go.
    public async Task<List<string>> GetNotifyServicesAsync(CancellationToken ct = default)
    {
        var all = await GetServicesAsync(ct);
        return NotifyServiceNames(all);
    }

    // Home Assistant lists one entry per domain. The notify domain is named here, so this client does not depend on the agents.
    static List<string> NotifyServiceNames(JsonElement all)
    {
        var names = new List<string>();
        if (all.ValueKind != JsonValueKind.Array)
        {
            return names;
        }

        foreach (var group in all.EnumerateArray())
        {
            if (!group.TryGetProperty("domain", out var domain) || domain.GetString() != "notify")
            {
                continue;
            }

            if (!group.TryGetProperty("services", out var services) || services.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            foreach (var service in services.EnumerateObject())
            {
                names.Add($"notify.{service.Name}");
            }
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }

    // Calls a service that answers with a response, and returns only that answer. Home Assistant wraps the answer in
    // service_response, next to the states the call changed. Null when there is no answer.
    public async Task<JsonElement?> CallServiceForResponseAsync(string domain, string service, object data, CancellationToken ct = default)
    {
        var path = $"api/services/{Uri.EscapeDataString(domain)}/{Uri.EscapeDataString(service)}?return_response";
        using var response = await SendRawAsync(HttpMethod.Post, path, data, ct);

        var reply = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (reply.ValueKind != JsonValueKind.Object || !reply.TryGetProperty("service_response", out var answer))
        {
            return null;
        }

        return answer;
    }
}
