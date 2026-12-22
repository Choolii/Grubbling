using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Checks;

// The checks of every goal, kept in goal-checks.json, newest last. Only the newest MaxEntries are kept. That is about two
// months for three daily goals, and it keeps the file small enough to rewrite on every check.
public sealed class GoalCheckStore(GrubblingSettings settings)
{
    public const int MaxEntries = 400;

    const string FileName = "goal-checks.json";

    // One JsonFile for the file, so its lock covers every write.
    readonly JsonFile<List<GoalCheck>> file = new(Path.Combine(settings.DataDirectory, FileName));

    public Task AddAsync(GoalCheck check, CancellationToken ct = default)
    {
        return file.ChangeAsync(checks => AddCapped(checks, check), ct);
    }

    // Every check of every goal, oldest first. The planner reads the file once per pass, and each goal takes its own from this.
    public Task<List<GoalCheck>> LoadAllAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    // Newest first. A goal that was deleted keeps its checks until they age out.
    public async Task<List<GoalCheck>> ListAsync(string instructionId, int limit, CancellationToken ct = default)
    {
        var checks = await file.LoadAsync(ct);

        return checks
            .Where(check => check.InstructionId == instructionId)
            .Reverse()
            .Take(limit)
            .ToList();
    }

    static void AddCapped(List<GoalCheck> checks, GoalCheck check)
    {
        checks.Add(check);

        var extra = checks.Count - MaxEntries;
        if (extra > 0)
        {
            checks.RemoveRange(0, extra);
        }
    }
}
