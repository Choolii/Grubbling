using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Grubbling.Settings;

namespace Grubbling.Mcp;

// Calls Grubbling's own web API, the same one the page calls. Every MCP tool that mirrors the page goes through here, so it
// gets the same checks and answers as the page without a second copy of the logic. The call goes to the page's port on
// this machine, never to the MCP port. A tool returns the answer's JSON as it is, or an error the AI can read.
public sealed class McpApi(HttpClient http, IServer server, McpSettings settings)
{
    public Task<string> GetAsync(string path, CancellationToken ct)
    {
        return SendAsync(HttpMethod.Get, path, null, ct);
    }

    public Task<string> PostAsync(string path, object? body, CancellationToken ct)
    {
        return SendAsync(HttpMethod.Post, path, body, ct);
    }

    public Task<string> PutAsync(string path, object? body, CancellationToken ct)
    {
        return SendAsync(HttpMethod.Put, path, body, ct);
    }

    public Task<string> DeleteAsync(string path, CancellationToken ct)
    {
        return SendAsync(HttpMethod.Delete, path, null, ct);
    }

    // True when the answer is not an error, so a change can be written on the timeline.
    public static bool IsError(string answer)
    {
        using var document = JsonDocument.Parse(answer);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("mcpError", out _);
    }

    async Task<string> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(BaseAddress(), path));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        using var response = await http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (response.IsSuccessStatusCode)
        {
            return string.IsNullOrWhiteSpace(text) ? """{"ok":true}""" : text;
        }

        return JsonSerializer.Serialize(new { mcpError = (int)response.StatusCode, answer = Parsed(text) });
    }

    // The page's own error answer, such as {"error":"..."}, kept as JSON when it is JSON.
    static object? Parsed(string text)
    {
        try
        {
            return string.IsNullOrWhiteSpace(text) ? null : JsonSerializer.Deserialize<JsonElement>(text);
        }
        catch (JsonException)
        {
            return text;
        }
    }

    // The client's own base address when one is set, as in tests. Otherwise the address the page listens on, on this machine.
    Uri BaseAddress()
    {
        if (http.BaseAddress is not null)
        {
            return http.BaseAddress;
        }

        var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        foreach (var address in addresses)
        {
            var uri = new Uri(address.Replace("*", "localhost").Replace("+", "localhost").Replace("[::]", "localhost").Replace("0.0.0.0", "localhost"));
            if (uri.Port != settings.Port)
            {
                return new UriBuilder(uri) { Host = "127.0.0.1" }.Uri;
            }
        }

        throw new InvalidOperationException("Grubbling's web address is not known yet.");
    }
}
