using System.Text.Json;

namespace Grubbling.Agents;

// The agent's own memory: it adds, changes or forgets one of its notes. Every agent has it, whether or not it is in its tools.
// A note is kept in agent-notes.json and read at the start of each run. A test run saves nothing, and says so.
public sealed class RememberTool(AgentNoteStore notes, TimeProvider timeProvider) : IAgentTool
{
    public const string ToolName = "remember";

    public string Name => ToolName;

    public string Description => "Add, change or forget one of your own notes. You read your notes at the start of every run.";

    public string Level => AgentToolLevels.Note;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "action": { "type": "string", "enum": ["add", "change", "forget"], "description": "What to do with a note" },
            "id": { "type": "string", "description": "The id of the note, for change and forget" },
            "text": { "type": "string", "description": "The note, at most 1000 characters, for add and change" }
          },
          "required": ["action"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var action = AgentArguments.Text(arguments, "action")?.Trim();

        if (action == "add")
        {
            return await AddAsync(arguments, context, ct);
        }

        if (action == "change")
        {
            return await ChangeAsync(arguments, context, ct);
        }

        if (action == "forget")
        {
            return await ForgetAsync(arguments, context, ct);
        }

        return AgentAnswer.Error("action must be add, change or forget.");
    }

    async Task<string> AddAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var text = AgentArguments.Text(arguments, "text")?.Trim();
        var problem = AgentNoteRules.TextProblem(text);
        if (problem is not null)
        {
            return AgentAnswer.Error(problem);
        }

        if (context.TestRun)
        {
            var count = (await notes.ListAsync(context.Agent.Id, ct)).Count;
            return count >= AgentNoteRules.MaxNotes
                ? AgentAnswer.Error(AgentNoteRules.FullMessage)
                : AgentAnswer.Json(new { ok = true, testRun = true });
        }

        var note = new AgentNote
        {
            AgentId = context.Agent.Id,
            Text = text!,
            Source = AgentNoteSources.Agent,
            CreatedUtc = timeProvider.GetUtcNow(),
            UpdatedUtc = timeProvider.GetUtcNow()
        };

        if (!await notes.TryAddAsync(note, ct))
        {
            return AgentAnswer.Error(AgentNoteRules.FullMessage);
        }

        return AgentAnswer.Json(new { ok = true, id = note.Id });
    }

    async Task<string> ChangeAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var id = AgentArguments.Text(arguments, "id")?.Trim();
        if (string.IsNullOrWhiteSpace(id))
        {
            return AgentAnswer.Error("id is needed: the note to change.");
        }

        var text = AgentArguments.Text(arguments, "text")?.Trim();
        var problem = AgentNoteRules.TextProblem(text);
        if (problem is not null)
        {
            return AgentAnswer.Error(problem);
        }

        if (context.TestRun)
        {
            return await ExistsAsync(id, context, ct)
                ? AgentAnswer.Json(new { ok = true, testRun = true })
                : NoteNotFound(id);
        }

        var changed = await notes.TryChangeAsync(context.Agent.Id, id, text!, timeProvider.GetUtcNow(), ct);
        if (changed is null)
        {
            return NoteNotFound(id);
        }

        return AgentAnswer.Json(new { ok = true, id });
    }

    async Task<string> ForgetAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var id = AgentArguments.Text(arguments, "id")?.Trim();
        if (string.IsNullOrWhiteSpace(id))
        {
            return AgentAnswer.Error("id is needed: the note to forget.");
        }

        if (context.TestRun)
        {
            return await ExistsAsync(id, context, ct)
                ? AgentAnswer.Json(new { ok = true, testRun = true })
                : NoteNotFound(id);
        }

        var deleted = await notes.DeleteAsync(context.Agent.Id, id, ct);
        return deleted ? AgentAnswer.Json(new { ok = true, id }) : NoteNotFound(id);
    }

    // A test run checks the id the same way a real run would, so the answer is the same, but it saves nothing.
    async Task<bool> ExistsAsync(string id, AgentToolContext context, CancellationToken ct)
    {
        var note = await notes.GetAsync(context.Agent.Id, id, ct);
        return note is not null;
    }

    static string NoteNotFound(string id)
    {
        return AgentAnswer.Error($"No note '{id}' for this agent.");
    }
}
