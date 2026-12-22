using Microsoft.Extensions.Logging;
using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Executor;

// Keeps the action log in log.json. Every action, skip, failure and override is written here, so the user
// can see what Grubbling did and why, even while nobody is looking.
public sealed class ActionLog(GrubblingSettings settings, ILogger<ActionLog> logger)
{
    // The file is rewritten on every entry, so it must stay small. The cap protects a busy home, and the age below keeps the
    // log in line with the daily reviews.
    public const int MaxEntries = 3000;

    // Entries older than this are dropped. It matches the two weeks of the Timeline and the reviews.
    public static readonly TimeSpan Retention = TimeSpan.FromDays(14);

    const string FileName = "log.json";

    // One JsonFile for the file, so its lock covers every write.
    readonly JsonFile<List<LogEntry>> file = new(Path.Combine(settings.DataDirectory, FileName));

    // The log goes to ILogger first, so an entry is still visible in the add-on log even if the file cannot be written.
    public async Task AddAsync(LogEntry entry, CancellationToken ct = default)
    {
        WriteToLogger(entry);
        await file.ChangeAsync(entries => AddCapped(entries, entry), ct);
    }

    // A plan is written only when it differs from the newest plan of the same goal. Replans every few minutes would otherwise
    // fill the log with copies of one plan. Returns false when the plan was the same, so nothing was written.
    public async Task<bool> AddPlanAsync(LogEntry entry, CancellationToken ct = default)
    {
        var added = false;
        await file.ChangeAsync(entries =>
        {
            if (IsRepeatOfNewestPlan(entries, entry))
            {
                return;
            }

            AddCapped(entries, entry);
            added = true;
        }, ct);

        if (added)
        {
            WriteToLogger(entry);
        }

        return added;
    }

    // Newest first. Entries are added in time order, so the end of the file is the newest.
    public async Task<List<LogEntry>> ListAsync(int limit, CancellationToken ct = default, string? instructionId = null)
    {
        var entries = await file.LoadAsync(ct);

        var newestFirst = new List<LogEntry>(entries);
        newestFirst.Reverse();
        return newestFirst.Where(entry => instructionId is null || entry.InstructionId == instructionId)
            .Take(limit)
            .ToList();
    }

    static bool IsRepeatOfNewestPlan(List<LogEntry> entries, LogEntry entry)
    {
        var newest = entries.LastOrDefault(item => item.Kind == LogKinds.Plan && item.InstructionId == entry.InstructionId);
        if (newest is null)
        {
            return false;
        }

        return newest.Message == entry.Message && SameBlocks(newest.Blocks, entry.Blocks);
    }

    static bool SameBlocks(List<LogBlock>? first, List<LogBlock>? second)
    {
        return (first ?? []).SequenceEqual(second ?? []);
    }

    // The age is counted from the newest entry, so the file needs no clock of its own.
    static void AddCapped(List<LogEntry> entries, LogEntry entry)
    {
        entries.Add(entry);
        entries.RemoveAll(item => item.TimeUtc < entry.TimeUtc - Retention);

        var extra = entries.Count - MaxEntries;
        if (extra > 0)
        {
            entries.RemoveRange(0, extra);
        }
    }

    void WriteToLogger(LogEntry entry)
    {
        if (entry.Kind == LogKinds.Failed || entry.Kind == LogKinds.Warning)
        {
            logger.LogWarning("{Kind} {InstructionId} {EntityId}: {Message}", entry.Kind, entry.InstructionId, entry.EntityId, entry.Message);
            return;
        }

        logger.LogInformation("{Kind} {InstructionId} {EntityId}: {Message}", entry.Kind, entry.InstructionId, entry.EntityId, entry.Message);
    }
}
