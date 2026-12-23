using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Grubbling.HomeModel;
using Grubbling.Rules;

namespace Grubbling.Agents;

// Checks a change the chat asks for and says it in words. It is asked twice: when the card is made, and again when the user
// approves. If what the change is about is different by then, the fingerprint is too, and nothing runs.
public sealed class ChatChangeDescriber(InstructionStore instructions, AgentStore agents, DeviceLookup devices)
{
    const int MaxNoteLength = 500;

    public async Task<ChatChange> DescribeAsync(string name, Dictionary<string, JsonElement> arguments, CancellationToken ct)
    {
        return name switch
        {
            "create_instruction" => CreateInstruction(Text(arguments, "text")),
            "redraft_instruction" => await RedraftAsync(Text(arguments, "id"), Text(arguments, "text"), ct),
            "activate_instruction" => await InstructionAsync("Switch on an instruction", Text(arguments, "id"), ct),
            "pause_instruction" => await InstructionAsync("Pause an instruction", Text(arguments, "id"), ct),
            "clear_override" => await ClearOverrideAsync(Text(arguments, "entityId"), ct),
            "remake_day_plan" => Change("Make the day plan again", "The AI plans the rest of the day anew."),
            "run_agent" => await RunAgentAsync(Text(arguments, "id"), ct),
            "add_home_note" => await AddNoteAsync(Text(arguments, "text"), Text(arguments, "entity_id"), ct),
            _ => ChatChange.Refused($"'{name}' is not a change the chat can make.")
        };
    }

    static ChatChange CreateInstruction(string text)
    {
        if (TextProblem(text) is { } problem)
        {
            return ChatChange.Refused(problem);
        }

        return Change("Create an instruction", $"{text}\n\nThe AI drafts it. It does nothing until it is switched on.");
    }

    async Task<ChatChange> RedraftAsync(string id, string text, CancellationToken ct)
    {
        if (TextProblem(text) is { } problem)
        {
            return ChatChange.Refused(problem);
        }

        var instruction = await instructions.GetAsync(id, ct);
        if (instruction is null)
        {
            return NoInstruction(id);
        }

        return Change("Rewrite an instruction", $"From: {instruction.Text}\n\nTo: {text}", ContentOf(instruction));
    }

    async Task<ChatChange> InstructionAsync(string title, string id, CancellationToken ct)
    {
        var instruction = await instructions.GetAsync(id, ct);
        if (instruction is null)
        {
            return NoInstruction(id);
        }

        var details = string.IsNullOrWhiteSpace(instruction.Summary)
            ? instruction.Text
            : $"{instruction.Text}\n\nWhat it does: {instruction.Summary}";
        return Change(title, details, ContentOf(instruction));
    }

    async Task<ChatChange> ClearOverrideAsync(string entityId, CancellationToken ct)
    {
        if (entityId.Length == 0)
        {
            return ChatChange.Refused("entityId is needed: the device, from get_overrides.");
        }

        var name = await DeviceNameAsync(entityId, ct);
        return Change("End a manual override", $"Grubbling takes back {name}, and may switch it again.");
    }

    async Task<ChatChange> RunAgentAsync(string id, CancellationToken ct)
    {
        var agent = await agents.GetAsync(id, ct);
        if (agent is null)
        {
            return ChatChange.Refused($"No agent with id '{id}'. Use get_agents to find it.");
        }

        return Change("Run an agent", $"{agent.Name} makes one test run. It looks and answers, and changes nothing.");
    }

    async Task<ChatChange> AddNoteAsync(string text, string entityId, CancellationToken ct)
    {
        if (text.Length is 0 or > MaxNoteLength)
        {
            return ChatChange.Refused($"text is needed, at most {MaxNoteLength} characters.");
        }

        var about = entityId.Length == 0 ? string.Empty : $"\n\nAbout: {await DeviceNameAsync(entityId, ct)}";
        return Change("Add a note about the home", text + about);
    }

    // The name with the id after it, since two devices may have the same name.
    async Task<string> DeviceNameAsync(string entityId, CancellationToken ct)
    {
        var device = await devices.FindDeviceAsync(entityId, ct);
        return device is null ? entityId : $"{device.Name} ({entityId})";
    }

    static string? TextProblem(string text)
    {
        return text.Length is 0 or > InstructionService.MaxTextLength
            ? $"text is needed, at most {InstructionService.MaxTextLength} characters."
            : null;
    }

    static ChatChange NoInstruction(string id)
    {
        return ChatChange.Refused($"No instruction with id '{id}'. Use get_instructions to find it.");
    }

    // What the instruction does, so a new draft of it is noticed even when its text is the same.
    static string ContentOf(Instruction instruction)
    {
        return JsonSerializer.Serialize(new { instruction.Rule, instruction.Goal, instruction.Adjustment, instruction.AiDecision });
    }

    static ChatChange Change(string title, string details, string content = "")
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{title}\n{details}\n{content}"));
        return new ChatChange(title, details, Convert.ToHexString(hash), null);
    }

    static string Text(Dictionary<string, JsonElement> arguments, string name)
    {
        return arguments.TryGetValue(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;
    }
}
