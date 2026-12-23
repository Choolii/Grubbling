using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.Agents;

// Checks a change the chat asks for and says it in words. It is asked twice: when the card is made, and again when the user
// approves. If what the change is about is different by then, the fingerprint is too, and nothing runs.
// A change that cannot work, such as pausing what is paused, gets no card.
public sealed class ChatChangeDescriber(
    InstructionService instructions,
    AgentStore agents,
    DeviceLookup devices,
    OverrideTracker overrides,
    GrubblingSettings settings,
    TimeProvider timeProvider)
{
    const int MaxNoteLength = 500;

    public async Task<ChatChange> DescribeAsync(string name, Dictionary<string, JsonElement> arguments, CancellationToken ct)
    {
        return name switch
        {
            "create_instruction" => CreateInstruction(Text(arguments, "text")),
            "redraft_instruction" => await RedraftAsync(Text(arguments, "id"), Text(arguments, "text"), ct),
            "answer_instruction" => await AnswerAsync(Text(arguments, "id"), Text(arguments, "answer"), ct),
            "activate_instruction" => await ActivateAsync(Text(arguments, "id"), ct),
            "pause_instruction" => await PauseAsync(Text(arguments, "id"), ct),
            "clear_override" => await ClearOverrideAsync(Text(arguments, "entityId"), ct),
            "remake_day_plan" => Change("Make the day plan again", "The AI plans the rest of the day anew."),
            "run_agent" => await RunAgentAsync(Text(arguments, "id"), ct),
            "add_home_note" => await AddNoteAsync(Text(arguments, "text"), Text(arguments, "entity_id"), ct),
            _ => ChatChange.Refused($"'{name}' is not a change the chat can make.")
        };
    }

    static ChatChange CreateInstruction(string text)
    {
        if (TextProblem("text", text) is { } problem)
        {
            return ChatChange.Refused(problem);
        }

        return Change("Create an instruction", $"{text}\n\nThe AI drafts it. It does nothing until it is switched on.");
    }

    async Task<ChatChange> RedraftAsync(string id, string text, CancellationToken ct)
    {
        if (TextProblem("text", text) is { } problem)
        {
            return ChatChange.Refused(problem);
        }

        var instruction = await FindAsync(id, ct);
        if (instruction is null)
        {
            return NoInstruction(id);
        }

        if (instruction.Status == InstructionStatus.Active)
        {
            return ChatChange.Refused("The instruction is on. Ask to pause it first, and rewrite it when that is done.");
        }

        return Change("Rewrite an instruction", $"From: {instruction.Text}\n\nTo: {text}", ContentOf(instruction));
    }

    async Task<ChatChange> AnswerAsync(string id, string answer, CancellationToken ct)
    {
        if (TextProblem("answer", answer) is { } problem)
        {
            return ChatChange.Refused(problem);
        }

        var instruction = await FindAsync(id, ct);
        if (instruction is null)
        {
            return NoInstruction(id);
        }

        if (instruction.Status != InstructionStatus.NeedsInfo)
        {
            return ChatChange.Refused("The instruction has no question to answer. To change it, use redraft_instruction.");
        }

        var details = $"{instruction.Text}\n\nQuestion: {string.Join(" ", instruction.Questions)}\n\nAnswer: {answer}";
        return Change("Answer a question about an instruction", details, ContentOf(instruction));
    }

    async Task<ChatChange> ActivateAsync(string id, CancellationToken ct)
    {
        var instruction = await FindAsync(id, ct);
        if (instruction is null)
        {
            return NoInstruction(id);
        }

        if (instruction.Status is not (InstructionStatus.Ready or InstructionStatus.Paused))
        {
            return ChatChange.Refused(WhyNotReady(instruction));
        }

        var details = InstructionWords(instruction);
        if (instruction.Warnings.Count > 0)
        {
            details += $"\n\nWarning: {string.Join(" ", instruction.Warnings)}";
        }

        if (settings.DryRun || instruction.PreviewOnly)
        {
            details += settings.DryRun ? "\n\nDry run is on, so no device is switched." : "\n\nIt runs as a preview, so no device is switched.";
        }

        return Change("Switch on an instruction", details, ContentOf(instruction));
    }

    static string WhyNotReady(Instruction instruction)
    {
        return instruction.Status switch
        {
            InstructionStatus.Active => "The instruction is already on.",
            InstructionStatus.NeedsInfo => $"The instruction needs an answer first: {string.Join(" ", instruction.Questions)}",
            _ => $"The instruction cannot be switched on: {string.Join(" ", instruction.Problems)}"
        };
    }

    async Task<ChatChange> PauseAsync(string id, CancellationToken ct)
    {
        var instruction = await FindAsync(id, ct);
        if (instruction is null)
        {
            return NoInstruction(id);
        }

        if (instruction.Status != InstructionStatus.Active)
        {
            return ChatChange.Refused("The instruction is not on, so there is nothing to pause.");
        }

        return Change("Pause an instruction", InstructionWords(instruction), ContentOf(instruction));
    }

    static string InstructionWords(Instruction instruction)
    {
        return string.IsNullOrWhiteSpace(instruction.Summary)
            ? instruction.Text
            : $"{instruction.Text}\n\nWhat it does: {instruction.Summary}";
    }

    async Task<ChatChange> ClearOverrideAsync(string entityId, CancellationToken ct)
    {
        if (entityId.Length == 0)
        {
            return ChatChange.Refused("entityId is needed: the device, from get_overrides.");
        }

        if (!await overrides.IsOverriddenAsync(entityId, timeProvider.GetUtcNow(), ct))
        {
            return ChatChange.Refused($"{entityId} has no manual override now. Use get_overrides to see them.");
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

    async Task<Instruction?> FindAsync(string id, CancellationToken ct)
    {
        try
        {
            return await instructions.GetAsync(id, ct);
        }
        catch (InstructionNotFoundException)
        {
            // The caller tells the model how to find the right id.
            return null;
        }
    }

    static string? TextProblem(string name, string text)
    {
        return text.Length is 0 or > InstructionService.MaxTextLength
            ? $"{name} is needed, at most {InstructionService.MaxTextLength} characters."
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
