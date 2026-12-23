using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Rules;

namespace Grubbling.Mcp;

// Says in words what an approved change led to, from the answer of the page's API. The card shows it, and the model reads
// it. The API can answer that all went well while the instruction could not be switched on, so the status is read too.
public static class ChatChangeOutcome
{
    const int MaxLength = 1000;

    public static string Of(string tool, string answer)
    {
        using var document = JsonDocument.Parse(answer);
        return AgentFormat.Cut(Words(tool, document.RootElement), MaxLength);
    }

    static string Words(string tool, JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object)
        {
            return "Done.";
        }

        if (json.TryGetProperty("mcpError", out _))
        {
            return $"It did not work. {ErrorOf(json)}";
        }

        if (tool == "run_agent")
        {
            return AgentWords(json);
        }

        // An instruction is the only other answer with a status.
        return AgentArguments.Text(json, "status") is { } status ? InstructionWords(tool, status, json) : "Done.";
    }

    static string ErrorOf(JsonElement json)
    {
        var said = json.TryGetProperty("answer", out var answer) ? AgentArguments.Text(answer, "error") : null;
        return said ?? "Grubbling gave no reason.";
    }

    static string AgentWords(JsonElement run)
    {
        var name = AgentArguments.Text(run, "agentName") ?? "The agent";
        if (AgentArguments.Text(run, "status") != AgentRunStatus.Done)
        {
            return $"{name} did not finish. {AgentArguments.Text(run, "problem")}".TrimEnd();
        }

        var said = AgentArguments.Text(run, "summary");
        return string.IsNullOrWhiteSpace(said) ? $"{name} ran, and had nothing to say." : $"{name} says: {said}";
    }

    // The id is named so the model can use it for the next step, such as switching on what was just drafted.
    static string InstructionWords(string tool, string status, JsonElement instruction)
    {
        var name = $"Instruction {AgentArguments.Text(instruction, "id")}";
        var words = status switch
        {
            InstructionStatus.Active => $"{name} is on.",
            InstructionStatus.Paused => $"{name} is paused.",
            InstructionStatus.Ready => $"{name} is ready, and not switched on yet. {AgentArguments.Text(instruction, "summary")}",
            InstructionStatus.NeedsInfo => $"{name} needs an answer first: {Lines(instruction, "questions")}",
            _ => $"{name} cannot be used as it is: {Lines(instruction, "problems")}"
        };

        var error = AgentArguments.Text(instruction, "automationError");
        var failed = tool == "activate_instruction" && status != InstructionStatus.Active ? "It could not be switched on. " : string.Empty;
        return $"{failed}{words.Trim()} {error}".TrimEnd();
    }

    static string Lines(JsonElement json, string name)
    {
        return json.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? string.Join(" ", list.EnumerateArray().Select(line => line.GetString()))
            : string.Empty;
    }
}
