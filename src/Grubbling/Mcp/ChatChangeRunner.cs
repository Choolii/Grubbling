using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Executor;

namespace Grubbling.Mcp;

// Runs a change from the chat that the user has just approved. Only AgentActionApprover calls it, after it has claimed the
// request, so each approval runs once. The change is checked again first, and goes through the page's own API.
public sealed class ChatChangeRunner(ChatChangeDescriber describer, McpChatTools tools, ActionLog log, TimeProvider timeProvider)
{
    // What happened, in one or two sentences. The card shows it, and the model reads it.
    public async Task<string> RunAsync(AgentActionRequest request, CancellationToken ct)
    {
        var arguments = request.Data ?? [];
        var change = await describer.DescribeAsync(request.Service, arguments, ct);
        if (change.Problem is not null)
        {
            return $"Nothing was done. {change.Problem}";
        }

        if (change.Fingerprint != request.Fingerprint)
        {
            return "Nothing was done, because it has changed since the card was made. Ask again.";
        }

        var tool = tools.ForApprovedChange(request.Service, McpChanges.ApprovedInChat(log, timeProvider));
        if (tool is null)
        {
            return "Nothing was done. The change is not known any more.";
        }

        return ChatChangeOutcome.Of(request.Service, await tool.InvokeAsync(JsonSerializer.SerializeToElement(arguments), ct));
    }
}
