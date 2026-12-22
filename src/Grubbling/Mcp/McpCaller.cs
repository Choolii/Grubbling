using Grubbling.Settings;

namespace Grubbling.Mcp;

// The MCP client that sent the request now. The listener guard finds it from the token (see McpHost) and keeps it on the
// request, so a tool can tell who is asking and whether that client may change things.
public sealed class McpCaller(IHttpContextAccessor accessor)
{
    const string ItemKey = "Grubbling.McpClient";

    public static void Remember(HttpContext context, McpClientView client)
    {
        context.Items[ItemKey] = client;
    }

    // Null outside an MCP request, such as in a test that calls a tool directly.
    public McpClientView? Client => accessor.HttpContext?.Items[ItemKey] as McpClientView;
}
