using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Grubbling.Settings;

namespace Grubbling.HomeAssistant;

// Listens for state changes on Home Assistant's event socket. One call is one connection. It throws when the
// handshake fails or the socket closes. Reconnecting is the caller's job.
public sealed partial class HomeAssistantEvents(GrubblingSettings settings)
{
    // A message can span several frames, such as a price sensor with a whole day of prices. Frames are read until the end.
    const int FrameSize = 16 * 1024;

    // Home Assistant echoes these ids back in its answers. They only have to be unique on one socket.
    const int StateSubscribeId = 1;
    const int AutomationSubscribeId = 2;
    const int PreviewSubscribeId = 3;

    // onSubscribed runs once the subscriptions are confirmed and before any event is read. The caller reloads every state
    // there, so no change falls into the gap between a reload and the subscription.
    public async Task ListenAsync(
        Func<Task> onSubscribed,
        Func<StateChange, Task> onChange,
        Func<AutomationFired, Task> onFired,
        CancellationToken ct)
    {
        RequireSettings();

        using var socket = new ClientWebSocket();

        // Home Assistant drops a socket that stops answering. The keep-alive ping finds that within about 20 seconds,
        // so a dead connection is noticed and reconnected instead of silently holding the executor.
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(20);

        await socket.ConnectAsync(WebSocketUrl.For(settings.HomeAssistantUrl), ct);

        await AuthenticateAsync(socket, ct);
        await SubscribeAsync(socket, ct);
        await onSubscribed();
        await ReadChangesAsync(socket, onChange, onFired, ct);
    }

    // Returns null for messages that are not automation runs of a Grubbling automation, such as other automations or the
    // subscription answer. An automation with no id has no item_id, and is skipped the same way.
    public static AutomationFired? TryParseAutomationFired(string json)
    {
        var message = ParseMessage(json);
        var evt = message.Event;
        if (message.Type != "event" || evt is null || evt.EventType is not ("automation_triggered" or AutomationFired.PreviewEvent))
        {
            return null;
        }

        var automationId = evt.Data?.ItemId;
        if (string.IsNullOrWhiteSpace(automationId))
        {
            return null;
        }

        return new AutomationFired(
            automationId,
            evt.Data?.EntityId ?? string.Empty,
            evt.Context?.Id ?? string.Empty,
            evt.Data?.Name ?? string.Empty)
        {
            IsPreview = evt.EventType == AutomationFired.PreviewEvent,
            BlockedBy = evt.Data?.BlockedBy
        };
    }

    // Returns null for messages that are not state changes, such as the subscription answer. Those are expected,
    // so they are skipped. A state_changed event with no data cannot be used, so it throws instead of being skipped.
    public static StateChange? TryParseStateChange(string json)
    {
        var message = ParseMessage(json);
        var evt = message.Event;
        if (message.Type != "event" || evt is null || evt.EventType != "state_changed")
        {
            return null;
        }

        var data = evt.Data ?? throw new InvalidOperationException("Home Assistant sent a state_changed event with no data.");
        if (string.IsNullOrWhiteSpace(data.EntityId))
        {
            throw new InvalidOperationException("Home Assistant sent a state_changed event with no entity_id.");
        }

        var contextId = evt.Context?.Id ?? string.Empty;
        return new StateChange(data.EntityId, data.OldState, data.NewState, contextId, evt.Context?.ParentId, evt.Context?.UserId);
    }

    // Home Assistant greets first and waits for the token. Anything else means the server is not the one Grubbling expects.
    async Task AuthenticateAsync(WebSocket socket, CancellationToken ct)
    {
        var greeting = await ReceiveMessageAsync(socket, ct);
        if (greeting.Type != "auth_required")
        {
            throw new InvalidOperationException($"Home Assistant sent '{greeting.Type}' before asking for a token.");
        }

        await SendJsonAsync(socket, new { type = "auth", access_token = settings.HomeAssistantToken }, ct);

        var answer = await ReceiveMessageAsync(socket, ct);
        if (answer.Type == "auth_ok")
        {
            return;
        }

        // The reason is Home Assistant's own text, such as "Invalid access token". The token is never put in the message.
        throw new InvalidOperationException($"Home Assistant refused the connection: {answer.Message ?? answer.Type}.");
    }

    // Without a checked answer, a refused subscription would look like a quiet home. Read each answer before subscribing again.
    static async Task SubscribeAsync(WebSocket socket, CancellationToken ct)
    {
        await SendJsonAsync(socket, new { id = StateSubscribeId, type = "subscribe_events", event_type = "state_changed" }, ct);
        await ReadAnswerAsync(socket, StateSubscribeId, "state_changed", ct);
        await SendJsonAsync(socket, new { id = AutomationSubscribeId, type = "subscribe_events", event_type = "automation_triggered" }, ct);
        await ReadAnswerAsync(socket, AutomationSubscribeId, "automation_triggered", ct);
        await SendJsonAsync(socket, new { id = PreviewSubscribeId, type = "subscribe_events", event_type = AutomationFired.PreviewEvent }, ct);
        await ReadAnswerAsync(socket, PreviewSubscribeId, AutomationFired.PreviewEvent, ct);
    }

    static async Task ReadAnswerAsync(WebSocket socket, int id, string eventType, CancellationToken ct)
    {
        while (true)
        {
            var message = await ReceiveMessageAsync(socket, ct);
            if (message.Type != "result" || message.Id != id)
            {
                continue;
            }

            if (message.Success == true)
            {
                return;
            }

            throw new InvalidOperationException($"Home Assistant did not accept the {eventType} subscription: {message.Error?.Message ?? message.Type}.");
        }
    }

    static async Task ReadChangesAsync(
        WebSocket socket,
        Func<StateChange, Task> onChange,
        Func<AutomationFired, Task> onFired,
        CancellationToken ct)
    {
        while (true)
        {
            var json = await ReceiveTextAsync(socket, ct);

            var change = TryParseStateChange(json);
            if (change is not null)
            {
                await onChange(change);
                continue;
            }

            var fired = TryParseAutomationFired(json);
            if (fired is not null)
            {
                await onFired(fired);
            }
        }
    }

    static async Task<SocketMessage> ReceiveMessageAsync(WebSocket socket, CancellationToken ct)
    {
        var json = await ReceiveTextAsync(socket, ct);
        return ParseMessage(json);
    }

    // Reads frames until the message ends. A close from Home Assistant throws, so the caller sees why the connection ended.
    static async Task<string> ReceiveTextAsync(WebSocket socket, CancellationToken ct)
    {
        var frame = new byte[FrameSize];
        using var text = new MemoryStream();

        while (true)
        {
            var result = await socket.ReceiveAsync(frame, ct);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                throw new InvalidOperationException($"Home Assistant closed the event connection: {result.CloseStatusDescription}");
            }

            text.Write(frame, 0, result.Count);
            if (result.EndOfMessage)
            {
                return Encoding.UTF8.GetString(text.ToArray());
            }
        }
    }

    static Task SendJsonAsync(WebSocket socket, object message, CancellationToken ct)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message);
        return socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
    }

    static SocketMessage ParseMessage(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<SocketMessage>(json)
                ?? throw new InvalidOperationException("Home Assistant sent an empty message.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("Home Assistant sent a message that is not JSON.", ex);
        }
    }

    void RequireSettings()
    {
        if (string.IsNullOrWhiteSpace(settings.HomeAssistantUrl))
        {
            throw new InvalidOperationException("Home Assistant URL is not set. Set Grubbling:HomeAssistantUrl.");
        }

        if (string.IsNullOrWhiteSpace(settings.HomeAssistantToken))
        {
            throw new InvalidOperationException("Home Assistant token is not set. Set Grubbling:HomeAssistantToken.");
        }
    }
}
