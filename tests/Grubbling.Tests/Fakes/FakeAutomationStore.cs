using System.Net;
using System.Text.Json.Nodes;

namespace Grubbling.Tests.Fakes;

// The automations Home Assistant keeps, one JSON config per id. Saving sets the id from the URL, as Home Assistant does.
// A missing automation answers 404 when read and 400 when deleted, the same as Home Assistant.
public sealed class FakeAutomationStore
{
    // The stored config of each automation, as JSON text, by id.
    public Dictionary<string, string> Saved { get; } = new();

    // What a read of a missing automation answers with. Home Assistant says "Resource not found". A test can change it.
    public string MissingBody { get; set; } = "{\"message\":\"Resource not found\"}";

    // Answers every request from this store. Pass it to FakeHttpHandler as its Answer.
    public (HttpStatusCode Status, string Body) Answer(FakeHttpHandler handler)
    {
        var id = handler.Path.Split('/').Last();

        return handler.Method switch
        {
            "POST" => Save(id, handler.Body),
            "GET" => Read(id),
            "DELETE" => Delete(id),
            _ => (HttpStatusCode.MethodNotAllowed, "{\"message\":\"Not allowed\"}")
        };
    }

    (HttpStatusCode Status, string Body) Save(string id, string body)
    {
        var config = JsonNode.Parse(body)!.AsObject();
        config["id"] = id;
        Saved[id] = config.ToJsonString();
        return (HttpStatusCode.OK, "{\"result\":\"ok\"}");
    }

    (HttpStatusCode Status, string Body) Read(string id)
    {
        return Saved.TryGetValue(id, out var json)
            ? (HttpStatusCode.OK, json)
            : (HttpStatusCode.NotFound, MissingBody);
    }

    (HttpStatusCode Status, string Body) Delete(string id)
    {
        if (Saved.Remove(id))
        {
            return (HttpStatusCode.OK, "{\"result\":\"ok\"}");
        }

        return (HttpStatusCode.BadRequest, "{\"message\":\"Resource not found\"}");
    }
}
