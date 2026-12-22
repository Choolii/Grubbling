using System.Text.Json;
using Grubbling.HomeAssistant;

namespace Grubbling.Tests.Fakes;

public static class EntityStates
{
    // Attribute values are plain strings here. That is enough for the rules these tests check.
    public static EntityState Create(string entityId, string state = "on", params (string Key, string Value)[] attributes)
    {
        var values = new Dictionary<string, JsonElement>();
        foreach (var (key, value) in attributes)
        {
            values[key] = JsonSerializer.SerializeToElement(value);
        }

        return new EntityState
        {
            EntityId = entityId,
            State = state,
            Attributes = values
        };
    }
}
