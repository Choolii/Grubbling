using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Agents;

// Keeps every agent's notes in agent-notes.json. Register it as a singleton: the JsonFile inside holds the lock for that file.
// Each method reads and writes in one lock, so the limit on the notes of an agent cannot be passed by two writes at once.
public sealed class AgentNoteStore(GrubblingSettings settings)
{
    const string FileName = "agent-notes.json";

    readonly JsonFile<List<AgentNote>> file = new(Path.Combine(settings.DataDirectory, FileName));

    // The notes of one agent, oldest first.
    public async Task<List<AgentNote>> ListAsync(string agentId, CancellationToken ct = default)
    {
        var all = await file.LoadAsync(ct);
        return all.Where(note => note.AgentId == agentId).ToList();
    }

    // Null when the agent has no note with this id.
    public async Task<AgentNote?> GetAsync(string agentId, string noteId, CancellationToken ct = default)
    {
        var all = await file.LoadAsync(ct);
        return all.FirstOrDefault(note => note.AgentId == agentId && note.Id == noteId);
    }

    // False when the agent already has the most notes. The count and the add are one write.
    public async Task<bool> TryAddAsync(AgentNote note, CancellationToken ct = default)
    {
        var added = false;

        await file.ChangeAsync(all =>
        {
            if (all.Count(item => item.AgentId == note.AgentId) >= AgentNoteRules.MaxNotes)
            {
                return;
            }

            all.Add(note);
            added = true;
        }, ct);

        return added;
    }

    // The note with its new text, or null when the agent has no note with this id. It keeps its place and its source.
    public async Task<AgentNote?> TryChangeAsync(string agentId, string noteId, string text, DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        AgentNote? changed = null;

        await file.ChangeAsync(all =>
        {
            var index = all.FindIndex(item => item.AgentId == agentId && item.Id == noteId);
            if (index < 0)
            {
                return;
            }

            changed = all[index] with { Text = text, UpdatedUtc = nowUtc };
            all[index] = changed;
        }, ct);

        return changed;
    }

    // False when the agent has no note with this id.
    public async Task<bool> DeleteAsync(string agentId, string noteId, CancellationToken ct = default)
    {
        var removed = 0;

        await file.ChangeAsync(all =>
        {
            removed = all.RemoveAll(item => item.AgentId == agentId && item.Id == noteId);
        }, ct);

        return removed > 0;
    }

    // Called when the agent is deleted, so its notes do not stay in the file.
    public Task DeleteForAgentAsync(string agentId, CancellationToken ct = default)
    {
        return file.ChangeAsync(all => all.RemoveAll(item => item.AgentId == agentId), ct);
    }
}
