using System.Net;
using System.Text;

namespace Grubbling.Tests.Fakes;

// Answers every request with the same canned response, unless the path has its own route.
// It remembers what was sent.
public sealed class FakeHttpHandler(HttpStatusCode status, string json, Dictionary<string, FakeRoute>? routesByPath = null) : HttpMessageHandler
{
    readonly Dictionary<string, FakeRoute> routes = routesByPath ?? new();

    public string Method { get; private set; } = string.Empty;

    public string Path { get; private set; } = string.Empty;

    // The query string with its "?", such as "?filter_entity_id=light.kitchen". Empty when there is none.
    public string Query { get; private set; } = string.Empty;

    public string? Authorization { get; private set; }

    public string Body { get; private set; } = string.Empty;

    // Every request as "METHOD /path", in order. A test checks that a call did or did not happen.
    public List<string> Calls { get; } = [];

    // The body of every request, in the same order as Calls. Empty for a request with no body, such as a GET.
    public List<string> Bodies { get; } = [];

    // Runs once, before the next answer is sent. A test uses it to make another request land in the middle of this one.
    public Func<Task>? BeforeResponse { get; set; }

    // When true, no answer ever comes. The request waits until it is cancelled, the way a model that is still thinking does.
    public bool NeverAnswers { get; set; }

    // Answers each request from the code that owns the fake, such as a home that remembers its state. The routes are
    // not used while this is set. It gets this handler, so it can read the method, the path, the query and the body.
    public Func<FakeHttpHandler, (HttpStatusCode Status, string Body)>? Answer { get; init; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Method = request.Method.Method;
        Path = request.RequestUri?.AbsolutePath ?? string.Empty;
        Query = request.RequestUri?.Query ?? string.Empty;
        Authorization = request.Headers.Authorization?.ToString();
        Body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken);
        Calls.Add($"{Method} {Path}");
        Bodies.Add(Body);

        if (NeverAnswers)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        await RunBeforeResponseOnceAsync();

        var (answerStatus, answerBody) = Answer is null
            ? await NextRouteAnswerAsync()
            : Answer(this);

        return new HttpResponseMessage(answerStatus)
        {
            Content = new StringContent(answerBody, Encoding.UTF8, "application/json")
        };
    }

    // A route whose key ends in * answers every path that starts with the key. Paths that carry a time, such as a
    // history call, cannot be known in advance, so a test names only their start.
    FakeRoute FindRoute()
    {
        if (routes.TryGetValue(Path, out var exact))
        {
            return exact;
        }

        var prefix = routes.Keys.FirstOrDefault(key => key.EndsWith('*') && Path.StartsWith(key[..^1], StringComparison.Ordinal));
        if (prefix is not null)
        {
            return routes[prefix];
        }

        return new FakeRoute(status, json);
    }

    async Task<(HttpStatusCode Status, string Body)> NextRouteAnswerAsync()
    {
        var route = FindRoute();
        await route.RunBeforeAnswerOnceAsync();
        return route.Next();
    }

    async Task RunBeforeResponseOnceAsync()
    {
        var hook = BeforeResponse;
        BeforeResponse = null;

        if (hook is not null)
        {
            await hook();
        }
    }
}
