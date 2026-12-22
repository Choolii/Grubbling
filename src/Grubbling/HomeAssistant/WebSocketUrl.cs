namespace Grubbling.HomeAssistant;

// The event socket is at /api/websocket. The supervisor proxy at http://supervisor/core is different:
// its socket is at /core/websocket. Using the wrong path fails the connection without a clear reason,
// so the path is chosen from the base URL.
public static class WebSocketUrl
{
    const string SupervisorPathEnd = "/core";

    public static Uri For(string baseUrl)
    {
        var uri = ParseHttpUrl(baseUrl);

        var scheme = uri.Scheme == Uri.UriSchemeHttps ? "wss" : "ws";

        // Keeps the host and port, and drops the http scheme, so ws:// or wss:// takes its place.
        var hostAndPort = uri.GetLeftPart(UriPartial.Authority)[uri.Scheme.Length..];

        var basePath = uri.AbsolutePath.TrimEnd('/');
        var socketPath = basePath.EndsWith(SupervisorPathEnd, StringComparison.Ordinal) ? "/websocket" : "/api/websocket";

        return new Uri(scheme + hostAndPort + basePath + socketPath);
    }

    static Uri ParseHttpUrl(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException("Home Assistant URL is not an absolute address.");
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("Home Assistant URL must start with http:// or https://.");
        }

        return uri;
    }
}
