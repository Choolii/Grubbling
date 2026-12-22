using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Grubbling.Settings;

namespace Grubbling.Disk;

// One retention policy: how long InfluxDB keeps what is written to it.
public sealed record InfluxRetention(string Name, string Duration, bool IsDefault)
{
    // InfluxDB writes "0s" for a policy that never deletes anything.
    public bool KeepsForever => Duration is "0s" or "0" or "INF";
}

// What InfluxDB holds: its retention policies, and how many points each entity got in the hours that were read.
public sealed record InfluxCounts(List<InfluxRetention> Retentions, Dictionary<string, int> PointsByEntity);

// Reads InfluxDB with read-only InfluxQL (SHOW and SELECT). It never writes or deletes.
// Works with InfluxDB 1.x, and with 2.x through its 1.x compatible /query API.
public sealed class InfluxClient(HttpClient http, GrubblingSettings settings)
{
    public InfluxSettings Settings => settings.Influx;

    public async Task<InfluxCounts> ReadAsync(int hours, CancellationToken ct = default)
    {
        var database = settings.Influx.Database;

        var policies = await QueryAsync($"SHOW RETENTION POLICIES ON \"{database}\"", ct);
        var retentions = ReadRetentions(policies);

        // Home Assistant tags each point with "domain" and "entity_id" (the id without its domain).
        var query = $"SELECT COUNT(\"value\") FROM /.*/ WHERE time > now() - {hours}h GROUP BY \"domain\", \"entity_id\"";
        var counts = await QueryAsync(query, ct);
        var points = ReadPoints(counts);

        return new InfluxCounts(retentions, points);
    }

    static List<InfluxRetention> ReadRetentions(JsonElement result)
    {
        var retentions = new List<InfluxRetention>();
        foreach (var row in Rows(result))
        {
            var name = Text(row, "name");
            var duration = Text(row, "duration");
            var isDefault = row.TryGetValue("default", out var value) && value.ValueKind == JsonValueKind.True;

            retentions.Add(new InfluxRetention(name, duration, isDefault));
        }

        return retentions;
    }

    static Dictionary<string, int> ReadPoints(JsonElement result)
    {
        var points = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var series in Series(result))
        {
            var entityId = EntityIdOf(series);
            if (entityId is null)
            {
                continue;
            }

            // An entity shows up under several measurements when its unit changed, so its counts are added up.
            points[entityId] = points.GetValueOrDefault(entityId) + SumCounts(series);
        }

        return points;
    }

    static string? EntityIdOf(JsonElement series)
    {
        if (!series.TryGetProperty("tags", out var tags) || tags.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var objectId = Tag(tags, "entity_id");
        if (objectId.Length == 0)
        {
            return null;
        }

        var domain = Tag(tags, "domain");
        return domain.Length == 0 ? objectId : $"{domain}.{objectId}";
    }

    static int SumCounts(JsonElement series)
    {
        var sum = 0;
        foreach (var row in RowsOf(series))
        {
            if (row.TryGetValue("count", out var count) && count.ValueKind == JsonValueKind.Number)
            {
                sum += count.GetInt32();
            }
        }

        return sum;
    }

    async Task<JsonElement> QueryAsync(string influxQl, CancellationToken ct)
    {
        var influx = settings.Influx;
        var url = $"{influx.Url.TrimEnd('/')}/query?db={Uri.EscapeDataString(influx.Database)}&q={Uri.EscapeDataString(influxQl)}";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = Login(influx);

        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var result = document.RootElement.GetProperty("results")[0].Clone();

        if (result.TryGetProperty("error", out var error))
        {
            throw new InvalidOperationException($"InfluxDB: {error.GetString()}");
        }

        return result;
    }

    // A token for InfluxDB 2.x, a user name and password for 1.x, or nothing when InfluxDB has no login.
    static AuthenticationHeaderValue? Login(InfluxSettings influx)
    {
        if (!string.IsNullOrWhiteSpace(influx.Token))
        {
            return new AuthenticationHeaderValue("Token", influx.Token);
        }

        if (string.IsNullOrWhiteSpace(influx.Username))
        {
            return null;
        }

        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{influx.Username}:{influx.Password}"));
        return new AuthenticationHeaderValue("Basic", basic);
    }

    static IEnumerable<JsonElement> Series(JsonElement result)
    {
        if (!result.TryGetProperty("series", out var series))
        {
            return [];
        }

        return series.EnumerateArray();
    }

    static IEnumerable<Dictionary<string, JsonElement>> Rows(JsonElement result)
    {
        return Series(result).SelectMany(RowsOf);
    }

    // Each row of a series as column name -> value.
    static IEnumerable<Dictionary<string, JsonElement>> RowsOf(JsonElement series)
    {
        if (!series.TryGetProperty("columns", out var columns) || !series.TryGetProperty("values", out var values))
        {
            yield break;
        }

        var names = columns.EnumerateArray().Select(column => column.GetString() ?? string.Empty).ToList();
        foreach (var value in values.EnumerateArray())
        {
            var cells = value.EnumerateArray().ToList();
            var row = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < names.Count && i < cells.Count; i++)
            {
                row[names[i]] = cells[i];
            }

            yield return row;
        }
    }

    static string Text(Dictionary<string, JsonElement> row, string column)
    {
        if (!row.TryGetValue(column, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return string.Empty;
        }

        return value.GetString() ?? string.Empty;
    }

    static string Tag(JsonElement tags, string name)
    {
        if (!tags.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return string.Empty;
        }

        return value.GetString() ?? string.Empty;
    }
}
