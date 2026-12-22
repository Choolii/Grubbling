using System.Text.Json;

namespace Grubbling.Storage;

// Makes an independent copy of a value by writing it to JSON and reading it back. A cache hands out copies, so a
// caller that changes an object without saving it cannot change what the next reader sees.
public static class JsonCopy
{
    // The same options as JsonFile, so a copy has exactly the shape the file has.
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static T Of<T>(T value)
    {
        var json = JsonSerializer.Serialize(value, Options);
        return JsonSerializer.Deserialize<T>(json, Options) ?? throw new InvalidOperationException("A copy came back empty.");
    }
}
