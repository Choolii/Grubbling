using System.Text.Json;
using System.Text.RegularExpressions;

namespace Grubbling.HomeAssistant;

// The registry part of the client. Areas and devices are not on the state objects, so templates read them. A template may
// print only 262144 characters, and a big home has more than that in one go. So the devices are read once, and the
// entities one domain at a time. Each line is one JSON array, parsed on its own.
public sealed partial class HomeAssistantClient
{
    // One line per unique device: id, name (the user's own name wins), manufacturer, model, integration. An identifier is a
    // (domain, id) pair, and its domain is the integration. A device with none gets null.
    const string DeviceTemplate = "{% set ns = namespace(ids=[]) %}{% for s in states %}{% set d = device_id(s.entity_id) %}"
        + "{% if d and d not in ns.ids %}{% set ns.ids = ns.ids + [d] %}"
        + "{{ [d, device_attr(d, 'name_by_user') or device_attr(d, 'name'), device_attr(d, 'manufacturer'), device_attr(d, 'model'), "
        + "((device_attr(d, 'identifiers') | list | first | first) if device_attr(d, 'identifiers') else none)] | tojson }}\n"
        + "{% endif %}{% endfor %}";

    // The domain goes into the template, so it must be only letters, digits and underscores.
    static readonly Regex DomainName = new("^[a-z0-9_]+$", RegexOptions.Compiled);

    // The registry of the given domains, by entity id: area and device of each entity, and the device's own details.
    // The calls go one at a time, so a small computer is not flooded. A domain that is not a plain name is skipped.
    public async Task<Dictionary<string, EntityRegistryLine>> GetEntityRegistryAsync(IEnumerable<string> domains, CancellationToken ct = default)
    {
        var devices = await GetDeviceLinesAsync(ct);
        var registry = new Dictionary<string, EntityRegistryLine>();

        foreach (var domain in domains.Where(domain => DomainName.IsMatch(domain)).Distinct())
        {
            foreach (var place in await GetEntityPlacesAsync(domain, ct))
            {
                devices.TryGetValue(place.DeviceId ?? string.Empty, out var device);

                registry[place.EntityId] = new EntityRegistryLine
                {
                    EntityId = place.EntityId,
                    Area = place.Area,
                    DeviceId = place.DeviceId,
                    DeviceName = device?.Name,
                    Manufacturer = device?.Manufacturer,
                    Model = device?.Model,
                    Integration = device?.Integration
                };
            }
        }

        return registry;
    }

    // Every device that has an entity, by device id.
    public async Task<Dictionary<string, DeviceLine>> GetDeviceLinesAsync(CancellationToken ct = default)
    {
        var text = await PostTemplateAsync(DeviceTemplate, ct);
        var devices = new Dictionary<string, DeviceLine>();

        foreach (var line in Lines(text))
        {
            var device = ParseDeviceLine(line);
            devices[device.DeviceId] = device;
        }

        return devices;
    }

    // The entities of one domain, with their area and device.
    public async Task<List<EntityPlaceLine>> GetEntityPlacesAsync(string domain, CancellationToken ct = default)
    {
        if (!DomainName.IsMatch(domain))
        {
            throw new ArgumentException($"'{domain}' is not a domain name.", nameof(domain));
        }

        var template = "{% for s in states." + domain + " %}{% set e = s.entity_id %}"
            + "{{ [e, area_name(e), device_id(e)] | tojson }}\n{% endfor %}";

        var text = await PostTemplateAsync(template, ct);
        return Lines(text).Select(ParsePlaceLine).ToList();
    }

    async Task<string> PostTemplateAsync(string template, CancellationToken ct)
    {
        using var response = await SendRawAsync(HttpMethod.Post, "api/template", new { template }, ct);
        return await response.Content.ReadAsStringAsync(ct);
    }

    static IEnumerable<string> Lines(string text)
    {
        return text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0);
    }

    static DeviceLine ParseDeviceLine(string line)
    {
        var items = ParseArray(line, 5, "device");
        return new DeviceLine(items[0] ?? throw NoId("device", line), items[1], items[2], items[3], items[4]);
    }

    static EntityPlaceLine ParsePlaceLine(string line)
    {
        var items = ParseArray(line, 3, "entity");
        return new EntityPlaceLine(items[0] ?? throw NoId("entity", line), items[1], items[2]);
    }

    static InvalidOperationException NoId(string kind, string line)
    {
        return new InvalidOperationException($"Home Assistant sent a {kind} line with no id: {Shorten(line)}");
    }

    static string?[] ParseArray(string line, int length, string kind)
    {
        string?[]? items;
        try
        {
            items = JsonSerializer.Deserialize<string?[]>(line);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Home Assistant sent a {kind} line that is not JSON: {Shorten(line)}", ex);
        }

        if (items is null || items.Length != length)
        {
            throw new InvalidOperationException($"Home Assistant sent a {kind} line of the wrong shape: {Shorten(line)}");
        }

        return items;
    }
}

// One device from the registry. Name is the name the user gave it, or else the integration's. Integration is the domain of
// the device's first identifier, such as "tuya", or null when it has none.
public sealed record DeviceLine(string DeviceId, string? Name, string? Manufacturer, string? Model, string? Integration);

// One entity with its area and its device. Both are null when Home Assistant has none.
public sealed record EntityPlaceLine(string EntityId, string? Area, string? DeviceId);
