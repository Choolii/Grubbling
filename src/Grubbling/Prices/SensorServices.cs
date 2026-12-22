using System.Text.Json;
using Grubbling.HomeAssistant;

namespace Grubbling.Prices;

// The price sensor's integration, such as nordpool, and the services of that integration that answer with a response.
// The AI is shown only these, and a recipe may call only one of them. A recipe can therefore never call any other service.
public sealed record SensorServices(string? Domain, List<ResponseService> Services)
{
    public bool Allows(string domain, string service)
    {
        return domain == Domain && Services.Any(item => item.Name == service);
    }

    // True when the service is allowed and every key of the data is one of the service's own fields. A recipe cannot
    // send data that the service does not describe.
    public bool AcceptsData(string domain, string service, IEnumerable<string> keys)
    {
        var found = Services.FirstOrDefault(item => item.Name == service);
        return domain == Domain && found is not null && keys.All(key => found.FieldNames.Contains(key));
    }

    // Empty when the sensor has no integration (a template sensor, for example), or its integration has no such service.
    public static async Task<SensorServices> LoadAsync(HomeAssistantClient homeAssistant, string entityId, CancellationToken ct = default)
    {
        var domain = await homeAssistant.GetIntegrationDomainAsync(entityId, ct);
        if (domain is null)
        {
            return new SensorServices(null, []);
        }

        var all = await homeAssistant.GetServicesAsync(ct);
        return new SensorServices(domain, ResponseServices(all, domain));
    }

    // api/services lists one entry per domain. Only a service with a "response" entry answers with data.
    static List<ResponseService> ResponseServices(JsonElement all, string domain)
    {
        var found = new List<ResponseService>();
        if (all.ValueKind != JsonValueKind.Array)
        {
            return found;
        }

        foreach (var group in all.EnumerateArray())
        {
            if (!IsDomain(group, domain))
            {
                continue;
            }

            if (!group.TryGetProperty("services", out var services) || services.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            foreach (var service in services.EnumerateObject())
            {
                if (service.Value.TryGetProperty("response", out _))
                {
                    found.Add(new ResponseService(service.Name, FieldsOf(service.Value), FieldNamesOf(service.Value)));
                }
            }
        }

        return found;
    }

    static bool IsDomain(JsonElement group, string domain)
    {
        return group.TryGetProperty("domain", out var name)
            && name.ValueKind == JsonValueKind.String
            && name.GetString() == domain;
    }

    // The service's own description of its data, kept as text so it can be shown to the AI as it is.
    static string FieldsOf(JsonElement service)
    {
        return service.TryGetProperty("fields", out var fields) ? fields.GetRawText() : "{}";
    }

    // The names of the service's fields, such as config_entry, date and areas for the Nord Pool service.
    static HashSet<string> FieldNamesOf(JsonElement service)
    {
        var names = new HashSet<string>();
        if (service.TryGetProperty("fields", out var fields) && fields.ValueKind == JsonValueKind.Object)
        {
            foreach (var field in fields.EnumerateObject())
            {
                names.Add(field.Name);
            }
        }

        return names;
    }
}

// A service that answers with a response. FieldsJson is the service's own description of its fields, and FieldNames
// are the names of those fields.
public sealed record ResponseService(string Name, string FieldsJson, HashSet<string> FieldNames);
