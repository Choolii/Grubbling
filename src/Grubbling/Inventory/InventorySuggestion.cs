namespace Grubbling.Inventory;

// The device profile fields the AI suggests for a group's main device. A null field is no suggestion, so approving
// leaves that field of the profile alone.
public sealed class InventorySuggestion
{
    public string? Room { get; set; }

    public List<string>? Nicknames { get; set; }

    public bool? CanShift { get; set; }

    public decimal? PowerKw { get; set; }

    public bool? IsProtected { get; set; }

    public string? Note { get; set; }
}
