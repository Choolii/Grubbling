using System.Text;
using System.Text.Json;

namespace Grubbling.Llm;

// Puts a streamed reply together, piece by piece, into the same shape as a reply that came whole. The rest of the client
// then reads both the same way. A tool call comes in pieces too: first its id and name, then its arguments bit by bit.
public sealed class StreamedReply
{
    readonly StringBuilder content = new();

    readonly List<StreamedCall> calls = [];

    ReplyUsage? usage;

    // True when the server said the reply is over. A stream that ends without it was cut off.
    public bool IsFinished { get; private set; }

    // Adds one piece. Returns the text in it, or null when it has none.
    public string? Add(StreamPiece piece)
    {
        usage = piece.Usage ?? usage;

        var choice = piece.Choices?.FirstOrDefault();
        if (choice?.FinishReason is not null)
        {
            IsFinished = true;
        }

        foreach (var call in choice?.Delta?.ToolCalls ?? [])
        {
            AddCall(call);
        }

        var text = choice?.Delta?.Content;
        content.Append(text);
        return string.IsNullOrEmpty(text) ? null : text;
    }

    public void Finish()
    {
        IsFinished = true;
    }

    void AddCall(StreamedCallPiece piece)
    {
        var call = CallFor(piece);
        call.Name += piece.Function?.Name;
        call.Arguments.Append(piece.Function?.Arguments);
    }

    // A new id starts a new call. Some servers give every call the same index, so the id is looked at first.
    StreamedCall CallFor(StreamedCallPiece piece)
    {
        var known = string.IsNullOrEmpty(piece.Id)
            ? calls.LastOrDefault(call => piece.Index is null || call.Index == piece.Index)
            : calls.LastOrDefault(call => call.Id == piece.Id);

        if (known is not null)
        {
            return known;
        }

        var added = new StreamedCall(piece.Id ?? string.Empty, piece.Index);
        calls.Add(added);
        return added;
    }

    // The reply as the JSON of a reply that was not streamed.
    public string ToJson()
    {
        var toolCalls = calls.Select(call => new
        {
            id = call.Id,
            type = "function",
            function = new { name = call.Name, arguments = call.ArgumentsJson }
        });

        return JsonSerializer.Serialize(new
        {
            choices = new[] { new { message = new { role = "assistant", content = content.ToString(), tool_calls = toolCalls } } },
            usage
        });
    }

    sealed class StreamedCall(string id, int? index)
    {
        public string Id { get; } = id;

        public int? Index { get; } = index;

        public string Name { get; set; } = string.Empty;

        public StringBuilder Arguments { get; } = new();

        public string ArgumentsJson => Arguments.Length == 0 ? "{}" : Arguments.ToString();
    }
}
