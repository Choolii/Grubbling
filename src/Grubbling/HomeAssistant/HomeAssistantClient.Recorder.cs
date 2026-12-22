using System.Text.Json;

namespace Grubbling.HomeAssistant;

public sealed partial class HomeAssistantClient
{
    // Home Assistant only gives history for named entities, and the names go in the address, so they are asked for in
    // batches small enough to keep the address short.
    public const int EntitiesPerHistoryRead = 50;

    // How many rows the recorder wrote per entity since a time. Each change is one row in the recorder's database, so
    // this shows which entities fill the disk. Each reply is read as it comes, because it can be large.
    public async Task<Dictionary<string, int>> CountRecordedChangesAsync(
        IEnumerable<string> entityIds,
        DateTimeOffset fromUtc,
        CancellationToken ct = default)
    {
        var from = Uri.EscapeDataString(IsoUtc(fromUtc));
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var batch in entityIds.Chunk(EntitiesPerHistoryRead))
        {
            var ids = Uri.EscapeDataString(string.Join(',', batch));
            var path = $"api/history/period/{from}?filter_entity_id={ids}&minimal_response&no_attributes&significant_changes_only=0";

            using var response = await SendRawAsync(HttpMethod.Get, path, null, ct);
            await using var stream = await response.Content.ReadAsStreamAsync(ct);

            await foreach (var group in JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(stream, cancellationToken: ct))
            {
                AddGroup(counts, group);
            }
        }

        return counts;
    }

    // A minimal reply names the entity only in the first state. That first state is how the entity was when the period
    // began, not a change in it, so it is not counted.
    static void AddGroup(Dictionary<string, int> counts, JsonElement group)
    {
        if (group.ValueKind != JsonValueKind.Array || group.GetArrayLength() == 0)
        {
            return;
        }

        var first = group[0];
        if (!first.TryGetProperty("entity_id", out var id) || id.ValueKind != JsonValueKind.String)
        {
            return;
        }

        counts[id.GetString()!] = group.GetArrayLength() - 1;
    }
}
