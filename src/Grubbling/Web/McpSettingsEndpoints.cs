using Grubbling.Settings;

namespace Grubbling.Web;

// The MCP page: the switch, and the clients with their own tokens. A token is in the answer only when it is made.
public static class McpSettingsEndpoints
{
    public static WebApplication MapMcpSettingsEndpoints(this WebApplication app)
    {
        app.MapGet("/api/mcp", Get);
        app.MapPut("/api/mcp", SetEnabledAsync);
        app.MapPost("/api/mcp/clients", AddClientAsync);
        app.MapPost("/api/mcp/clients/{id}/token", NewTokenAsync);
        app.MapPut("/api/mcp/clients/{id}", SetCanChangeAsync);
        app.MapDelete("/api/mcp/clients/{id}", RemoveClientAsync);
        return app;
    }

    static IResult Get(McpSettings settings)
    {
        return Results.Ok(settings.View);
    }

    static async Task<IResult> SetEnabledAsync(McpEnabledRequest request, McpSettings settings, CancellationToken ct)
    {
        try
        {
            return Results.Ok(await settings.SetEnabledAsync(request.Enabled, ct));
        }
        catch (McpSettingsInputException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    static async Task<IResult> AddClientAsync(McpClientRequest request, McpSettings settings, CancellationToken ct)
    {
        try
        {
            return Results.Ok(await settings.AddClientAsync(request.Name, ct));
        }
        catch (McpSettingsInputException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    static async Task<IResult> NewTokenAsync(string id, McpSettings settings, CancellationToken ct)
    {
        var made = await settings.NewTokenAsync(id, ct);
        return made is null ? NoClient(id) : Results.Ok(made);
    }

    static async Task<IResult> SetCanChangeAsync(string id, McpClientChange request, McpSettings settings, CancellationToken ct)
    {
        var client = await settings.SetCanChangeAsync(id, request.CanChange, ct);
        return client is null ? NoClient(id) : Results.Ok(client);
    }

    static async Task<IResult> RemoveClientAsync(string id, McpSettings settings, CancellationToken ct)
    {
        return await settings.RemoveClientAsync(id, ct) ? Results.Ok(settings.View) : NoClient(id);
    }

    static IResult NoClient(string id)
    {
        return Results.NotFound(new { error = $"No MCP client with id '{id}'." });
    }
}

public sealed record McpEnabledRequest(bool Enabled);

public sealed record McpClientRequest(string? Name);

public sealed record McpClientChange(bool CanChange);
