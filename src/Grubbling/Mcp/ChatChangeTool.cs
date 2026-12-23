using System.Text.Json;
using Grubbling.Agents;

namespace Grubbling.Mcp;

// An MCP tool that changes something, as the chat has it: calling it changes nothing. It makes a card in the chat, and the
// change runs when the user approves it there (see ChatChangeRunner).
public sealed class ChatChangeTool(McpChatTool tool, ChatChangeDescriber describer, AgentActionStore requests, TimeProvider timeProvider) : IAgentTool
{
    // How long a card waits for the user. A chat may be read hours later.
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    const string RightWords = "Needs the client's right to change Grubbling.";

    const string ApprovalWords = "Nothing happens until the user approves it on a card in the chat.";

    public string Name => tool.Name;

    public string Description => tool.Description.Replace(RightWords, ApprovalWords, StringComparison.Ordinal);

    public string Level => AgentToolLevels.Act;

    public JsonElement Parameters => tool.Parameters;

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var kept = ChatChanges.Keep(Name, arguments);
        var change = await describer.DescribeAsync(Name, kept, ct);
        if (change.Problem is not null)
        {
            return AgentAnswer.Error(change.Problem);
        }

        var waiting = await requests.ListPendingAsync(ct);
        if (waiting.Any(item => MainAgent.Is(item.AgentId) && item.Service == Name && item.Fingerprint == change.Fingerprint))
        {
            return AgentAnswer.Error("The user already has a card for this change. Wait for the answer.");
        }

        var now = timeProvider.GetUtcNow();
        var added = await requests.AddAsync(new AgentActionRequest
        {
            AgentId = MainAgent.Id,
            RunId = context.RunId,
            Service = Name,
            Data = kept,
            Title = change.Title,
            Details = change.Details,
            Fingerprint = change.Fingerprint,
            CreatedUtc = now,
            ExpiresUtc = now + Lifetime
        }, ct);

        if (!added)
        {
            return AgentAnswer.Error($"{AgentActionStore.MaxPendingPerAgent} changes already wait for the user. Wait until they are answered.");
        }

        return AgentAnswer.Json(new { ok = true, note = "Not done yet. The user has a card in the chat and must press Approve." });
    }
}
