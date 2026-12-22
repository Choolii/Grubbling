using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Agents;

// Keeps the chat with every agent in agent-messages.json. Each agent keeps its newest messages only (see AgentMessageRules).
// Register it as a singleton: the JsonFile inside holds the lock for that file.
public sealed class AgentMessageStore(GrubblingSettings settings)
{
    const string FileName = "agent-messages.json";

    readonly JsonFile<List<AgentMessage>> file = new(Path.Combine(settings.DataDirectory, FileName));

    // The messages of one agent, oldest first.
    public async Task<List<AgentMessage>> ListAsync(string agentId, CancellationToken ct = default)
    {
        var all = await file.LoadAsync(ct);
        return all
            .Where(message => message.AgentId == agentId)
            .OrderBy(message => message.TimeUtc)
            .ToList();
    }

    public async Task AddAsync(AgentMessage message, CancellationToken ct = default)
    {
        await file.ChangeAsync(all =>
        {
            all.Add(message);
            KeepNewest(all, message.AgentId);
        }, ct);
    }

    // A question is refused once the run has asked maxPerRun questions. The count and the add are one write.
    public async Task<bool> TryAddQuestionAsync(AgentMessage message, int maxPerRun, CancellationToken ct = default)
    {
        var added = false;

        await file.ChangeAsync(all =>
        {
            var asked = all.Count(item => item.AgentId == message.AgentId && item.RunId == message.RunId && item.IsQuestion);
            if (asked >= maxPerRun)
            {
                return;
            }

            all.Add(message);
            KeepNewest(all, message.AgentId);
            added = true;
        }, ct);

        return added;
    }

    // Marks the agent's messages from the agent as read, at this time. The ones already read keep their time.
    public Task MarkReadAsync(string agentId, DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        return file.ChangeAsync(all =>
        {
            for (var index = 0; index < all.Count; index++)
            {
                var message = all[index];
                if (message.AgentId == agentId && message.From == AgentMessageFrom.Agent && message.ReadUtc is null)
                {
                    all[index] = message with { ReadUtc = nowUtc };
                }
            }
        }, ct);
    }

    // Called when the agent is deleted, so its chat does not stay in the file.
    public Task DeleteForAgentAsync(string agentId, CancellationToken ct = default)
    {
        return file.ChangeAsync(all => all.RemoveAll(message => message.AgentId == agentId), ct);
    }

    // Drops the oldest messages of one agent past the limit. The other agents' messages are not touched.
    static void KeepNewest(List<AgentMessage> all, string agentId)
    {
        var dropped = all
            .Where(message => message.AgentId == agentId)
            .OrderByDescending(message => message.TimeUtc)
            .Skip(AgentMessageRules.KeptPerAgent)
            .ToList();

        all.RemoveAll(message => dropped.Contains(message));
    }
}
