namespace Grubbling.Inventory;

// The shape the inventory prompt asks for. Every part may be left out, so each one is checked after reading (see InventoryReader).
public sealed class InventoryReply
{
    public List<InventoryGroupReply?>? Groups { get; set; }

    public List<EntityTextReply?>? Concerns { get; set; }

    public List<EntityTextReply?>? Questions { get; set; }
}

public sealed class InventoryGroupReply
{
    public string? Title { get; set; }

    public List<string?>? EntityIds { get; set; }

    public string? MainEntityId { get; set; }

    public InventorySuggestion? Suggestion { get; set; }

    public string? Reason { get; set; }
}

public sealed class EntityTextReply
{
    public List<string?>? EntityIds { get; set; }

    public string? Text { get; set; }
}
