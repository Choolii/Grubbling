using System.Text.Json;

namespace Grubbling.Tests.Fakes;

// The fake LLM. Tests give it the text the model would write, and it wraps that text the way the chat API does.
public static class FakeLlm
{
    public const string Path = "/v1/chat/completions";

    public static string[] Completions(params string[] modelTexts)
    {
        return modelTexts.Select(Completion).ToArray();
    }

    static string Completion(string modelText)
    {
        return JsonSerializer.Serialize(new { choices = new[] { new { message = new { role = "assistant", content = modelText } } } });
    }

    // The input the AI was sent, as JSON. The request holds it as the text of the user's message, so it is read twice.
    public static JsonDocument InputSent(string requestBody)
    {
        using var request = JsonDocument.Parse(requestBody);
        var user = request.RootElement.GetProperty("messages").EnumerateArray()
            .Last(message => message.GetProperty("role").GetString() == "user");
        return JsonDocument.Parse(user.GetProperty("content").GetString()!);
    }

    // A reply in the tool shape: the text the model wrote (null for none), the calls it asked for, and the usage.
    // Each call is (id, tool name, arguments as JSON text).
    public static string ToolReply(string? content, int promptTokens, int completionTokens, params (string Id, string Name, string Arguments)[] calls)
    {
        var toolCalls = calls.Select(call => new
        {
            id = call.Id,
            type = "function",
            function = new { name = call.Name, arguments = call.Arguments }
        });

        return JsonSerializer.Serialize(new
        {
            choices = new[] { new { message = new { role = "assistant", content, tool_calls = toolCalls.ToList() } } },
            usage = new { prompt_tokens = promptTokens, completion_tokens = completionTokens }
        });
    }
}
