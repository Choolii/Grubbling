using System.Net;
using Grubbling.Settings;

namespace Grubbling.Web;

// The page and its API have no login of their own: Home Assistant's ingress is the login. Other add-ons share a network with
// this one and could call the port directly, so in the add-on only ingress gets in. The MCP port has its own guard (see McpHost).
public static class PageGuard
{
    // The address ingress always calls from, fixed by the Supervisor.
    static readonly IPAddress Ingress = IPAddress.Parse("172.30.32.2");

    public static void Use(WebApplication app, GrubblingSettings settings, McpSettings mcp)
    {
        if (!settings.OnlyIngress)
        {
            return;
        }

        app.Use(async (context, next) =>
        {
            var isMcpListener = context.Connection.LocalPort == mcp.Port;
            if (!isMcpListener && !IsAllowed(context.Connection.RemoteIpAddress, context.Request.Path))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            await next(context);
        });
    }

    // The add-on itself may call too, because the MCP tools use the same API. The health path is open for the watchdog, which
    // does not come through ingress. It says only that the app runs.
    public static bool IsAllowed(IPAddress? caller, PathString path)
    {
        if (path.Equals("/health", StringComparison.Ordinal))
        {
            return true;
        }

        if (caller is null)
        {
            return false;
        }

        // A listener for both IP versions shows an IPv4 caller as an IPv6 address.
        var address = caller.IsIPv4MappedToIPv6 ? caller.MapToIPv4() : caller;
        return IPAddress.IsLoopback(address) || address.Equals(Ingress);
    }
}
