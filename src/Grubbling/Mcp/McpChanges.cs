using System.Text.Json;
using Grubbling.Executor;

namespace Grubbling.Mcp;

// Runs a change an MCP client asked for. Only a client the user gave the right to change may, and each change that went
// through is written on the timeline under the client's name, so the user can see who did what.
// A change the user approved in the chat goes the same way, and is written as the user's.
public sealed class McpChanges(McpCaller? caller, ActionLog log, TimeProvider timeProvider, bool approvedInChat = false)
{
    public const string NotAllowed = "This MCP client may only read. The user can let it change Grubbling on Settings → MCP.";

    // The right to make a change the user has just approved on a card in the chat. No MCP client is involved.
    public static McpChanges ApprovedInChat(ActionLog log, TimeProvider timeProvider)
    {
        return new McpChanges(null, log, timeProvider, approvedInChat: true);
    }

    // What says the change on the timeline, such as "Deleted instruction 1234abcd". Returns the page's answer, or an error.
    public async Task<string> RunAsync(string what, Func<Task<string>> change, CancellationToken ct)
    {
        var client = caller?.Client;
        if (!approvedInChat && client is not { CanChange: true })
        {
            return JsonSerializer.Serialize(new { mcpError = 403, answer = new { error = NotAllowed } });
        }

        var answer = await change();
        if (!McpApi.IsError(answer))
        {
            await log.AddAsync(new LogEntry
            {
                TimeUtc = timeProvider.GetUtcNow(),
                Kind = approvedInChat ? LogKinds.ChatChange : LogKinds.McpChange,
                AgentName = client?.Name,
                Message = what
            }, ct);
        }

        return answer;
    }
}
