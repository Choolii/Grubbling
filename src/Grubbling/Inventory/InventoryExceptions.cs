namespace Grubbling.Inventory;

// Something the inventory cannot do right now, such as a second run while one is going. Answered with 409.
public sealed class InventoryStateException(string message) : Exception(message);

// No group has this index. Answered with 404.
public sealed class InventoryGroupNotFoundException(int index) : Exception($"No inventory group {index}.");

// The AI did not answer, or its answer could not be used. Answered with 502.
public sealed class InventoryAiException(string message) : Exception(message);

// A save refused the suggestion. Answered with 404 when the device is gone, and with 400 otherwise.
public sealed class InventorySaveException(string message, bool notFound) : Exception(message)
{
    public bool NotFound { get; } = notFound;
}
