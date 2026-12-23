using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Executor;

namespace Grubbling.Mcp;

// Runs a change from the chat that the user has just approved. Only AgentActionApprover calls it, after it has claimed the
// request, so each approval runs once. The change is checked again first, and goes through the page's own API.
public sealed class ChatChangeRunner(ChatChangeDescriber describer, McpChatTools tools, ActionLog log, TimeProvider timeProvider)
{
    const int MaxAnswerLength = 500;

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

        return Outcome(await tool.InvokeAsync(JsonSerializer.SerializeToElement(arguments), ct));
    }

    // The page's API answers with JSON: an error, a run of an agent, an instruction, or nothing worth telling.
    static string Outcome(string answer)
    {
        using var document = JsonDocument.Parse(answer);
        var json = document.RootElement;
        if (json.ValueKind != JsonValueKind.Object)
        {
            return "Done.";
        }

        if (json.TryGetProperty("mcpError", out _))
        {
            return $"It did not work. {ErrorOf(json)}";
        }

        if (AgentArguments.Text(json, "agentName") is { } agent)
        {
            var said = AgentArguments.Text(json, "summary");
            return $"Done. {agent} says: {AgentFormat.Cut(string.IsNullOrWhiteSpace(said) ? "(nothing)" : said, MaxAnswerLength)}";
        }

        // An instruction. Its id lets the model read the new draft, and its status says whether it can be switched on.
        if (AgentArguments.Text(json, "id") is { } id && AgentArguments.Text(json, "status") is { } status)
        {
            return $"Done. Instruction {id} is now {status}.";
        }

        return "Done.";
    }

    static string ErrorOf(JsonElement json)
    {
        var said = json.TryGetProperty("answer", out var answer) ? AgentArguments.Text(answer, "error") : null;
        return AgentFormat.Cut(said ?? "Grubbling gave no reason.", MaxAnswerLength);
    }
}
