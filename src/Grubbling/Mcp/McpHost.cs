using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Grubbling.Settings;

namespace Grubbling.Mcp;

public static class McpHost
{
    public static void ConfigureListener(IWebHostBuilder webHost, int port = McpSettings.DefaultPort)
    {
        var urls = webHost.GetSetting(WebHostDefaults.ServerUrlsKey);
        if (!string.IsNullOrWhiteSpace(urls))
        {
            webHost.UseUrls($"{urls};http://*:{port}");
            return;
        }

        var httpPorts = webHost.GetSetting("http_ports") ?? "8099";
        webHost.UseSetting("http_ports", $"{httpPorts};{port}");
    }

    public static void AddServer(IServiceCollection services)
    {
        // The generated output schemas require nullable record fields to be present even when their value is null.
        var toolJsonOptions = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.Never
        };
        services.AddHttpContextAccessor();
        services.AddTransient<McpCaller>();
        services.AddTransient<McpChanges>();

        // Longer than the ten minutes the user may give a slow AI model, so a draft is not cut off here.
        services.AddHttpClient<McpApi>(http => http.Timeout = TimeSpan.FromMinutes(11));

        // The tools are split by the page they mirror: instructions, agents, and the home with its prices, reviews and upkeep.
        services.AddMcpServer()
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools<GrubblingMcpTools>(toolJsonOptions)
            .WithTools<McpInstructionTools>(toolJsonOptions)
            .WithTools<McpAgentTools>(toolJsonOptions)
            .WithTools<McpAgentFormTools>(toolJsonOptions)
            .WithTools<McpAgentChatTools>(toolJsonOptions)
            .WithTools<McpHomeTools>(toolJsonOptions)
            .WithTools<McpPriceTools>(toolJsonOptions)
            .WithTools<McpUpkeepTools>(toolJsonOptions)
            .WithTools<McpHandbookTools>(toolJsonOptions);
    }

    public static void UseListenerGuard(WebApplication app, McpSettings settings)
    {
        app.Use(async (context, next) =>
        {
            var isMcpListener = context.Connection.LocalPort == settings.Port;
            var isMcpPath = context.Request.Path.Equals("/mcp", StringComparison.Ordinal);

            if (isMcpListener)
            {
                if (!isMcpPath)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                var state = settings.Current;
                if (!state.Enabled)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                var client = await ClientOfAsync(context, settings);
                if (client is null)
                {
                    context.Response.Headers.WWWAuthenticate = "Bearer";
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }

                McpCaller.Remember(context, client);
            }
            else if (isMcpPath)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            await next(context);
        });
    }

    public static void MapEndpoint(WebApplication app)
    {
        app.MapMcp("/mcp");
    }

    // The client whose token the bearer header holds, or null (see McpSettings).
    static async Task<McpClientView?> ClientOfAsync(HttpContext context, McpSettings settings)
    {
        if (!AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization, out var header)
            || !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(header.Parameter))
        {
            return null;
        }

        return await settings.FindClientAsync(header.Parameter, context.RequestAborted);
    }
}
