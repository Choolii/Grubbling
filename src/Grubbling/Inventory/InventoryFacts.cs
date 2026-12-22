using Grubbling.HomeModel;

namespace Grubbling.Inventory;

// What the home holds, as code read it. A run keeps its facts, and the AI reads them. Noise is counted here, not listed,
// so the facts stay short. Outages are the mass failures that code found, and the entities in them are marked in Groups.
public sealed record InventoryFacts(
    int EntityCount,
    List<NoiseCount> Noise,
    List<FactGroup> Groups,
    List<MemoryNote> Notes,
    List<Outage> Outages);

// How many entities of one kind were left out as noise, such as "update" or "signal strength".
public sealed record NoiseCount(string Kind, int Count);

// One Home Assistant device, or one entity that has no device. Use is the week's use line, or null when there is none.
public sealed record FactGroup(
    string Title,
    string? Area,
    string? Manufacturer,
    string? Model,
    string? Use,
    List<FactEntity> Entities);

// One kept entity. Profile is what the user already said about it, or null when nothing was said.
public sealed record FactEntity(
    string EntityId,
    string Name,
    string Domain,
    string? DeviceClass,
    string State,
    string? Unit,
    string Alive,
    DeviceProfile? Profile);
