using System.Text.Json.Serialization;

namespace Grubbling.Llm;

// One message in a chat. Role is "system", "user" or "assistant", the words the chat API expects.
// The JSON names are set here, so the request to the API and the stored conversation have the same shape.
public sealed record ChatMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content)
{
    public static ChatMessage User(string content)
    {
        return new ChatMessage("user", content);
    }

    public static ChatMessage Assistant(string content)
    {
        return new ChatMessage("assistant", content);
    }
}
