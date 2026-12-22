using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Checks;

// The rule runs, kept in rule-runs.json, newest last. Each rule keeps its newest MaxPerInstruction runs, so one chatty rule
// cannot push the runs of the others out of the file. That is enough for weeks of daily rules, and keeps the file small
// enough to rewrite on every change.
public sealed class RuleRunStore(GrubblingSettings settings)
{
    public const int MaxPerInstruction = 100;

    const string FileName = "rule-runs.json";

    // One JsonFile for the file, so its lock covers every write.
    readonly JsonFile<List<RuleRun>> file = new(Path.Combine(settings.DataDirectory, FileName));

    public Task AddAsync(RuleRun run, CancellationToken ct = default)
    {
        return file.ChangeAsync(runs => AddCapped(runs, run), ct);
    }

    // Replaces the stored run with the same instruction, context and time. A run that is not stored is left alone.
    public Task UpdateAsync(RuleRun run, CancellationToken ct = default)
    {
        return file.ChangeAsync(runs =>
        {
            var index = runs.FindIndex(item =>
                item.InstructionId == run.InstructionId
                && item.ContextId == run.ContextId
                && item.FiredUtc == run.FiredUtc);
            if (index >= 0)
            {
                runs[index] = run;
            }
        }, ct);
    }

    // Newest first. With no instruction id, the runs of every rule are listed.
    public async Task<List<RuleRun>> ListAsync(string? instructionId, int limit, CancellationToken ct = default)
    {
        var runs = await file.LoadAsync(ct);

        return runs
            .Where(run => instructionId is null || run.InstructionId == instructionId)
            .Reverse()
            .Take(limit)
            .ToList();
    }

    // Every run of every rule, oldest first. The daily review reads the runs of one day from these.
    public async Task<List<RuleRun>> AllAsync(CancellationToken ct = default)
    {
        return await file.LoadAsync(ct);
    }

    // Every run of one rule, oldest first. Used to see whether a time rule ran at its time.
    public async Task<List<RuleRun>> RunsOfAsync(string instructionId, CancellationToken ct = default)
    {
        var runs = await file.LoadAsync(ct);
        return runs.Where(run => run.InstructionId == instructionId).ToList();
    }

    // Drops the oldest runs of this rule only, once it has more than the cap. The other rules are not counted.
    static void AddCapped(List<RuleRun> runs, RuleRun run)
    {
        runs.Add(run);

        var ofThisRule = runs.Where(item => item.InstructionId == run.InstructionId).Count();
        var extra = ofThisRule - MaxPerInstruction;
        if (extra <= 0)
        {
            return;
        }

        var oldest = runs.Where(item => item.InstructionId == run.InstructionId).Take(extra).ToList();
        foreach (var item in oldest)
        {
            runs.Remove(item);
        }
    }
}
