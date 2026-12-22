using System.Net.WebSockets;
using System.Text.Json;

namespace Grubbling.HomeAssistant;

// Commands that only the socket has, not the REST API: disabling an entity, and the Energy dashboard's solar forecast. Each
// opens its own short connection: greet, log in, send one command, read its answer, close. The event connection is left alone.
public sealed partial class HomeAssistantEvents
{
    const int CommandId = 1;

    // Disables the entity the way a user does under Settings → Entities. Home Assistant then stops its state and its history.
    // The user can turn it on again there. Throws with Home Assistant's own reason when it refuses.
    public async Task DisableEntityAsync(string entityId, CancellationToken ct)
    {
        var command = new { id = CommandId, type = "config/entity_registry/update", entity_id = entityId, disabled_by = "user" };
        await RunCommandAsync(command, "disable the entity", ct);
    }

    // The forecasts of the integrations the user picked in the Energy dashboard, by config entry. Empty when there is none.
    public Task<JsonElement> ReadSolarForecastAsync(CancellationToken ct)
    {
        return RunCommandAsync(new { id = CommandId, type = "energy/solar_forecast" }, "give the solar forecast", ct);
    }

    // purpose finishes the sentence "Home Assistant did not ..." when it refuses.
    async Task<JsonElement> RunCommandAsync(object command, string purpose, CancellationToken ct)
    {
        RequireSettings();

        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(WebSocketUrl.For(settings.HomeAssistantUrl), ct);
        await AuthenticateAsync(socket, ct);

        await SendJsonAsync(socket, command, ct);
        var result = await ReadCommandAnswerAsync(socket, purpose, ct);

        // The answer is already here, so the goodbye is sent without waiting for Home Assistant's. A connection that drops now
        // must not lose the answer.
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "done", ct);
        return result;
    }

    static async Task<JsonElement> ReadCommandAnswerAsync(WebSocket socket, string purpose, CancellationToken ct)
    {
        while (true)
        {
            var message = await ReceiveMessageAsync(socket, ct);
            if (message.Type != "result" || message.Id != CommandId)
            {
                continue;
            }

            if (message.Success == true)
            {
                return message.Result;
            }

            throw new InvalidOperationException($"Home Assistant did not {purpose}: {message.Error?.Message ?? message.Type}.");
        }
    }
}
