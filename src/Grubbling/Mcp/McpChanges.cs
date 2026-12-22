using System.Text.Json;
using Grubbling.Executor;

namespace Grubbling.Mcp;

// Runs a change an MCP client asked for. Only a client the user gave the right to change may, and each change that went
// through is written on the timeline under the client's name, so the user can see who did what.
public sealed class McpChanges(McpCaller caller, ActionLog log, TimeProvider timeProvider)
{
    public const string NotAllowed = "This MCP client may only read. The user can let it change Grubbling on Settings → MCP.";

    // What says the change on the timeline, such as "Deleted instruction 1234abcd". Returns the page's answer, or an error.
    public async Task<string> RunAsync(string what, Func<Task<string>> change, CancellationToken ct)
    {
        var client = caller.Client;
        if (client is null || !client.CanChange)
        {
            return JsonSerializer.Serialize(new { mcpError = 403, answer = new { error = NotAllowed } });
        }

        var answer = await change();
        if (!McpApi.IsError(answer))
        {
            await log.AddAsync(new LogEntry
            {
                TimeUtc = timeProvider.GetUtcNow(),
                Kind = LogKinds.McpChange,
                AgentName = client.Name,
                Message = what
            }, ct);
        }

        return answer;
    }
}
