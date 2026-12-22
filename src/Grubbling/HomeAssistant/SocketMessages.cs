using System.Text.Json;
using System.Text.Json.Serialization;

namespace Grubbling.HomeAssistant;

// The parts of a Home Assistant socket message that Grubbling reads. Other fields are ignored.
// Every message has a type. Some also carry success, a message, an error, or an event.
internal sealed class SocketMessage
{
    [JsonPropertyName("id")]
    public int? Id { get; init; }

    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("success")]
    public bool? Success { get; init; }

    // What a command answered with. Its shape depends on the command.
    [JsonPropertyName("result")]
    public JsonElement Result { get; init; }

    // auth_invalid puts its reason here.
    [JsonPropertyName("message")]
    public string? Message { get; init; }

    // A failed result puts its reason here.
    [JsonPropertyName("error")]
    public SocketError? Error { get; init; }

    [JsonPropertyName("event")]
    public SocketEvent? Event { get; init; }
}

internal sealed class SocketError
{
    [JsonPropertyName("message")]
    public string? Message { get; init; }
}

internal sealed class SocketEvent
{
    [JsonPropertyName("event_type")]
    public string? EventType { get; init; }

    [JsonPropertyName("data")]
    public SocketEventData? Data { get; init; }

    [JsonPropertyName("context")]
    public SocketContext? Context { get; init; }
}

internal sealed class SocketEventData
{
    [JsonPropertyName("entity_id")]
    public string? EntityId { get; init; }

    [JsonPropertyName("old_state")]
    public EntityState? OldState { get; init; }

    [JsonPropertyName("new_state")]
    public EntityState? NewState { get; init; }

    // The id the automation has in its config. Both the normal event and the preview use it.
    [JsonPropertyName("item_id")]
    public string? ItemId { get; init; }

    // automation_triggered only: the name the automation has in Home Assistant, such as "Morning coffee".
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("blocked_by")]
    public string? BlockedBy { get; init; }
}

// The context of an event. The parent is the context of the action that caused this one, and the user is set when a
// person did it in Home Assistant. Both are null for changes that nothing caused, such as a device on its own.
internal sealed class SocketContext
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("parent_id")]
    public string? ParentId { get; init; }

    [JsonPropertyName("user_id")]
    public string? UserId { get; init; }
}
