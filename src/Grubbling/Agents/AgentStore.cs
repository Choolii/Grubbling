using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Agents;

// Keeps every agent in agents.json. Register it as a singleton: the JsonFile inside holds the lock for that file.
public sealed class AgentStore(GrubblingSettings settings)
{
    const string FileName = "agents.json";

    readonly JsonFile<List<Agent>> file = new(Path.Combine(settings.DataDirectory, FileName));

    int version;

    // Goes up on every save and delete. A reader that keeps its own copy of the agents reads the file again only when this changed.
    public int Version => Volatile.Read(ref version);

    public Task<List<Agent>> ListAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    // Null when no agent has the id. The caller turns that into a 404.
    public async Task<Agent?> GetAsync(string id, CancellationToken ct = default)
    {
        var agents = await file.LoadAsync(ct);
        return agents.FirstOrDefault(agent => agent.Id == id);
    }

    // Adds the agent, or replaces the one with the same id. The write time is set here.
    public async Task SaveAsync(Agent agent, CancellationToken ct = default)
    {
        await file.ChangeAsync(agents =>
        {
            agent.UpdatedUtc = DateTimeOffset.UtcNow;

            var index = agents.FindIndex(existing => existing.Id == agent.Id);
            if (index < 0)
            {
                agents.Add(agent);
                return;
            }

            agents[index] = agent;
        }, ct);

        Interlocked.Increment(ref version);
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        var found = false;

        await file.ChangeAsync(agents =>
        {
            found = agents.RemoveAll(agent => agent.Id == id) > 0;
        }, ct);

        Interlocked.Increment(ref version);
        return found;
    }
}
