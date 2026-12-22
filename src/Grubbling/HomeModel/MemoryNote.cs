namespace Grubbling.HomeModel;

// A fact the user taught in plain text, such as "the bathroom floor takes 2 hours to warm up".
public sealed class MemoryNote
{
    // Short, so it is easy to read and to name in a URL.
    public string Id { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    // Optional. Set when the note is about one device.
    public string? EntityId { get; set; }

    public DateTimeOffset CreatedUtc { get; set; }
}
