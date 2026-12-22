namespace Grubbling.HomeAssistant;

// One state_changed event. OldState is null when the entity is new. NewState is null when it was removed.
// ParentId and UserId come from the event's context. They say what caused the change (see SwitchCauses).
public sealed record StateChange(
    string EntityId,
    EntityState? OldState,
    EntityState? NewState,
    string ContextId,
    string? ParentId = null,
    string? UserId = null);
