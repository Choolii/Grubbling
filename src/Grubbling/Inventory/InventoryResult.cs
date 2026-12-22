namespace Grubbling.Inventory;

// One AI answer after code has checked it. Every entity id in it was in the input.
public sealed record InventoryResult(List<ResultGroup> Groups, List<EntityText> Concerns, List<EntityText> Questions);

// Devices the AI says belong together. The suggestion is for the main device only.
public sealed record ResultGroup(
    string Title,
    List<string> EntityIds,
    string MainEntityId,
    InventorySuggestion Suggestion,
    string Reason);
