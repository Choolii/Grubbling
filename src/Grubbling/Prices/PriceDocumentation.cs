using Grubbling.Executor;
using Grubbling.HomeModel;

namespace Grubbling.Prices;

// The last try of learning a price sensor: the public documentation of its integration. It is read only when the user
// allowed it in Settings. A lookup that read the page is written in the action log as "Looked up". A lookup that failed is
// written as a warning instead, so the log never says "looked up" about a page that was not read.
public sealed class PriceDocumentation(
    DocumentationClient client,
    HomeStore store,
    ActionLog log,
    TimeProvider timeProvider)
{
    // Null when no lookup is made, because the user did not allow it, or because the domain is not one that can go into a
    // page address. Otherwise the text of the page. A failed lookup ends learning with a reason that says so.
    public async Task<string?> ReadForLearningAsync(string? domain, string sensorId, string problem, CancellationToken ct)
    {
        var home = await store.LoadAsync(ct);
        if (!home.AllowOnlineLookup || !DocumentationClient.IsValidDomain(domain))
        {
            return null;
        }

        string text;
        try
        {
            text = await client.ReadAsync(domain, ct);
        }
        catch (DocumentationLookupFailedException ex)
        {
            await log.AddAsync(new LogEntry
            {
                TimeUtc = timeProvider.GetUtcNow(),
                Kind = LogKinds.Warning,
                EntityId = sensorId,
                Message = $"The online lookup of the documentation of {domain} failed: {ex.Message}."
            }, ct);

            throw new RecipeLearnFailedException($"{problem}. The online lookup of the documentation failed too: {ex.Message}.");
        }

        await log.AddAsync(new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = LogKinds.Learned,
            EntityId = sensorId,
            Message = $"Looked up the documentation of {domain} online to learn the price sensor."
        }, ct);

        return text;
    }
}
