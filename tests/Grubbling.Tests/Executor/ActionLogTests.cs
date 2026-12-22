using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Executor;
using Grubbling.Storage;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Executor;

public sealed class ActionLogTests
{
    static readonly DateTimeOffset NowUtc = InstructionRig.NowUtc;

    [Fact]
    public async Task ListAsync_ReturnsEmpty_WhenFileIsMissing()
    {
        using var folder = new TempDirectory();
        var log = CreateLog(folder);

        var entries = await log.ListAsync(10);

        Assert.Empty(entries);
    }

    [Fact]
    public async Task ListAsync_ReturnsNewestFirst()
    {
        using var folder = new TempDirectory();
        var log = CreateLog(folder);
        await log.AddAsync(Entry("first"));
        await log.AddAsync(Entry("second"));
        await log.AddAsync(Entry("third"));

        var entries = await log.ListAsync(10);

        Assert.Equal(["third", "second", "first"], entries.Select(entry => entry.Message));
    }

    [Fact]
    public async Task ListAsync_ReturnsNoMoreThanTheLimit()
    {
        using var folder = new TempDirectory();
        var log = CreateLog(folder);
        await log.AddAsync(Entry("first"));
        await log.AddAsync(Entry("second"));
        await log.AddAsync(Entry("third"));

        var entries = await log.ListAsync(2);

        Assert.Equal(["third", "second"], entries.Select(entry => entry.Message));
    }

    // The cap is checked with a full file written directly, because adding 3001 entries one by one would rewrite the file each time.
    [Fact]
    public async Task AddAsync_KeepsOnlyTheNewestMaxEntries()
    {
        using var folder = new TempDirectory();
        var full = Enumerable.Range(0, ActionLog.MaxEntries).Select(index => Entry($"entry {index}")).ToList();
        await SeedAsync(folder, full);
        var log = CreateLog(folder);

        // One more entry: the oldest one must be dropped.
        await log.AddAsync(Entry("newest"));

        var entries = await log.ListAsync(ActionLog.MaxEntries + 10);

        Assert.Equal(ActionLog.MaxEntries, entries.Count);
        Assert.Equal("newest", entries.First().Message);
        Assert.Equal("entry 1", entries.Last().Message);
    }

    [Fact]
    public async Task AddAsync_DropsEntriesOlderThanTwoWeeks_CountedFromTheNewest()
    {
        using var folder = new TempDirectory();
        var log = CreateLog(folder);
        await log.AddAsync(EntryAt("fifteen days old", NowUtc.AddDays(-15)));
        await log.AddAsync(EntryAt("thirteen days old", NowUtc.AddDays(-13)));

        await log.AddAsync(EntryAt("now", NowUtc));

        var messages = (await log.ListAsync(10)).Select(entry => entry.Message);
        Assert.Equal(["now", "thirteen days old"], messages);
    }

    [Fact]
    public async Task AddPlanAsync_DoesNotWriteAPlanThatIsTheSameAsTheNewestOfThatGoal()
    {
        using var folder = new TempDirectory();
        var log = CreateLog(folder);

        var first = await log.AddPlanAsync(PlanEntry("goal1", "Planned heater: 1 run.", Block(5)));
        var second = await log.AddPlanAsync(PlanEntry("goal1", "Planned heater: 1 run.", Block(5)));

        Assert.True(first);
        Assert.False(second);
        Assert.Single(await log.ListAsync(10));
    }

    [Fact]
    public async Task AddPlanAsync_WritesAPlanWhoseBlocksChanged()
    {
        using var folder = new TempDirectory();
        var log = CreateLog(folder);
        await log.AddPlanAsync(PlanEntry("goal1", "Planned heater: 1 run.", Block(5)));

        var added = await log.AddPlanAsync(PlanEntry("goal1", "Planned heater: 1 run.", Block(6)));

        Assert.True(added);
        Assert.Equal(2, (await log.ListAsync(10)).Count);
    }

    [Fact]
    public async Task AddPlanAsync_WritesAPlanWhoseMessageChanged()
    {
        using var folder = new TempDirectory();
        var log = CreateLog(folder);
        await log.AddPlanAsync(PlanEntry("goal1", "Planned heater: 1 run.", Block(5)));

        var added = await log.AddPlanAsync(PlanEntry("goal1", "Planned heater: 2 runs.", Block(5)));

        Assert.True(added);
    }

    [Fact]
    public async Task AddPlanAsync_ComparesOnlyWithTheNewestPlanOfTheSameGoal()
    {
        using var folder = new TempDirectory();
        var log = CreateLog(folder);
        await log.AddPlanAsync(PlanEntry("goal1", "Planned heater: 1 run.", Block(5)));
        await log.AddPlanAsync(PlanEntry("goal2", "Planned heater: 1 run.", Block(5)));

        var added = await log.AddPlanAsync(PlanEntry("goal1", "Planned heater: 1 run.", Block(5)));

        Assert.False(added);
        Assert.Equal(2, (await log.ListAsync(10)).Count);
    }

    [Fact]
    public async Task AddPlanAsync_KeepsDetailsAndBlocks()
    {
        using var folder = new TempDirectory();
        var log = CreateLog(folder);
        var entry = PlanEntry("goal1", "Planned heater: 1 run.", Block(5)) with
        {
            Details = [new LogDetail("Chosen", "05:00–06:00")]
        };

        await log.AddPlanAsync(entry);

        var saved = Assert.Single(await log.ListAsync(10));
        Assert.Equal(entry.Details, saved.Details);
        Assert.Equal(entry.Blocks, saved.Blocks);
    }

    [Fact]
    public async Task Entries_SurviveARestart()
    {
        using var folder = new TempDirectory();
        await CreateLog(folder).AddAsync(Entry("kept"));

        var restarted = CreateLog(folder);

        var entry = Assert.Single(await restarted.ListAsync(10));
        Assert.Equal("kept", entry.Message);
    }

    [Fact]
    public async Task Entry_KeepsEveryField()
    {
        using var folder = new TempDirectory();
        var log = CreateLog(folder);
        var entry = new LogEntry
        {
            TimeUtc = NowUtc,
            Kind = LogKinds.Failed,
            InstructionId = "abc12345",
            EntityId = "switch.floor_heat",
            Service = "switch.turn_on",
            Message = "switch.turn_on on switch.floor_heat failed after 3 attempts: busy"
        };

        await log.AddAsync(entry);

        var saved = Assert.Single(await log.ListAsync(10));
        Assert.Equal(entry, saved);
    }

    static async Task SeedAsync(TempDirectory folder, List<LogEntry> entries)
    {
        var file = new JsonFile<List<LogEntry>>(Path.Combine(folder.Folder, "log.json"));
        await file.SaveAsync(entries);
    }

    static LogEntry EntryAt(string message, DateTimeOffset time)
    {
        return new LogEntry { TimeUtc = time, Kind = LogKinds.Ran, Message = message };
    }

    static LogEntry PlanEntry(string goal, string message, LogBlock block)
    {
        return new LogEntry
        {
            TimeUtc = NowUtc,
            Kind = LogKinds.Plan,
            InstructionId = goal,
            Message = message,
            Blocks = [block]
        };
    }

    static LogBlock Block(int hour)
    {
        return new LogBlock(NowUtc.AddHours(hour), NowUtc.AddHours(hour + 1));
    }

    static ActionLog CreateLog(TempDirectory folder)
    {
        return new ActionLog(TestSettings.For(folder.Folder), NullLogger<ActionLog>.Instance);
    }

    static LogEntry Entry(string message)
    {
        return new LogEntry
        {
            TimeUtc = NowUtc,
            Kind = LogKinds.Ran,
            Message = message
        };
    }
}
