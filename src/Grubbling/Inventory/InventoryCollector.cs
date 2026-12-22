using Grubbling.HomeAssistant;
using Grubbling.HomeModel;

namespace Grubbling.Inventory;

// Reads the home for the inventory. It only reads Home Assistant and the store: nothing here changes a device or a setting.
public sealed class InventoryCollector(
    HomeAssistantClient homeAssistant,
    HomeStore store,
    InventoryUseReader useReader,
    TimeProvider timeProvider)
{
    // onEntities is told how many entities were read before the history is read. The page shows that while the run goes on.
    public async Task<InventoryFacts> CollectAsync(TimeZoneInfo zone, Func<int, Task> onEntities, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();

        var states = await homeAssistant.GetStatesAsync(ct);
        await onEntities(states.Count);

        // Noise domains are left out before asking, so a big home stays under the size a template may print.
        var domains = states.Select(state => state.Domain).Where(domain => !NoiseRules.IsNoisyDomain(domain)).Distinct();
        var registry = await homeAssistant.GetEntityRegistryAsync(domains, ct);
        var home = await store.LoadAsync(ct);
        var facts = InventoryGroups.Build(states, registry, home, zone, nowUtc);

        var groups = await useReader.AddUseAsync(facts.Groups, nowUtc, zone, ct);
        return facts with { Groups = groups };
    }
}

