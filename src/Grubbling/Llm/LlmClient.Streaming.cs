using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Grubbling.Llm;

// The part of the client that reads a reply while the model writes it. The answer is the whole reply in the end, in the
// same JSON as a reply that was not streamed.
public sealed partial class LlmClient
{
    const string StreamDataStart = "data:";

    const string StreamEnd = "[DONE]";

    static bool IsStreamRejected(HttpStatusCode status, string text)
    {
        return status == HttpStatusCode.BadRequest && text.Contains("stream", StringComparison.OrdinalIgnoreCase);
    }

    // The usage is asked for as well, because a streamed reply leaves it out otherwise.
    static void AskForStream(Dictionary<string, object?> body)
    {
        body["stream"] = true;
        body["stream_options"] = new { include_usage = true };
    }

    static void AskForWholeReply(Dictionary<string, object?> body)
    {
        body.Remove("stream");
        body.Remove("stream_options");
    }

    // A server that does not stream answers with a whole reply, and that is read as it is.
    async Task<(HttpStatusCode Status, string Body)> PostStreamAsync(ResolvedModel model, object body, Action<string> onText, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BuildUri(model.BaseUrl));
        AddAuthorization(request, model.ApiKey);
        request.Content = JsonContent.Create(body);

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        var isStream = response.Content.Headers.ContentType?.MediaType == "text/event-stream";
        if (!IsSuccess(response.StatusCode) || !isStream)
        {
            return (response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return (response.StatusCode, await ReadStreamAsync(model, stream, onText, ct));
    }

    static async Task<string> ReadStreamAsync(ResolvedModel model, Stream stream, Action<string> onText, CancellationToken ct)
    {
        using var reader = new StreamReader(stream);
        var reply = new StreamedReply();

        while (await reader.ReadLineAsync(ct) is { } line)
        {
            // Empty lines and comments keep the connection open. They say nothing.
            if (!line.StartsWith(StreamDataStart, StringComparison.Ordinal))
            {
                continue;
            }

            var data = line[StreamDataStart.Length..].Trim();
            if (data == StreamEnd)
            {
                reply.Finish();
                break;
            }

            var text = reply.Add(ReadPiece(model, data));
            if (text is not null)
            {
                onText(text);
            }
        }

        if (!reply.IsFinished)
        {
            throw new HttpRequestException("The AI's answer was cut off before it was finished.");
        }

        return reply.ToJson();
    }

    static StreamPiece ReadPiece(ResolvedModel model, string data)
    {
        StreamPiece piece;
        try
        {
            piece = JsonSerializer.Deserialize<StreamPiece>(data, ReplyOptions) ?? new StreamPiece(null, null, null);
        }
        catch (JsonException ex)
        {
            throw new HttpRequestException("The LLM reply is not JSON.", ex);
        }

        if (piece.Error is { ValueKind: not JsonValueKind.Null } error)
        {
            throw new HttpRequestException($"The LLM failed while it was answering: {ShortenBody(HideKey(model.ApiKey, error.ToString()))}");
        }

        return piece;
    }
}
