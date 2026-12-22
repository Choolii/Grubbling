using Grubbling.Executor;
using Grubbling.Planner;
using Xunit;

namespace Grubbling.Tests.Planner;

public sealed class LoggedRunTimeTests
{
    const string Instruction = "inst0001";
    const string Device = "switch.water_heater";

    // The window opens at 05:30 UTC and is read up to 10:00 UTC.
    static readonly DateTimeOffset FromUtc = new(2026, 11, 6, 5, 30, 0, TimeSpan.Zero);
    static readonly DateTimeOffset NowUtc = new(2026, 11, 6, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ARunThatEnds_CountsFromItsTurnOnToItsTurnOff()
    {
        var entries = NewestFirst(
            Entry(LogKinds.Ran, "switch.turn_on", Hour(7)),
            Entry(LogKinds.Ran, "switch.turn_off", Hour(8, 30)));

        Assert.Equal([new TimeBlock(Hour(7), Hour(8, 30))], LoggedRunTime.Runs(entries, Instruction, Device, FromUtc, NowUtc));
    }

    [Fact]
    public void ARunThatIsStillOpen_CountsUntilNow()
    {
        var entries = NewestFirst(Entry(LogKinds.Ran, "switch.turn_on", Hour(9)));

        Assert.Equal([new TimeBlock(Hour(9), NowUtc)], LoggedRunTime.Runs(entries, Instruction, Device, FromUtc, NowUtc));
    }

    [Fact]
    public void ARunThatStartedBeforeTheWindow_CountsOnlyInsideTheWindow()
    {
        var entries = NewestFirst(
            Entry(LogKinds.Ran, "switch.turn_on", Hour(4)),
            Entry(LogKinds.Ran, "switch.turn_off", Hour(6)));

        Assert.Equal([new TimeBlock(FromUtc, Hour(6))], LoggedRunTime.Runs(entries, Instruction, Device, FromUtc, NowUtc));
    }

    [Fact]
    public void DryRunsFailuresOtherGoalsAndOtherDevices_CountForNothing()
    {
        var entries = NewestFirst(
            Entry(LogKinds.DryRun, "switch.turn_on", Hour(7)),
            Entry(LogKinds.DryRun, "switch.turn_off", Hour(8)),
            Entry(LogKinds.Failed, "switch.turn_on", Hour(7)),
            Entry(LogKinds.Failed, "switch.turn_off", Hour(8)),
            Entry(LogKinds.Ran, "switch.turn_on", Hour(7), instructionId: "inst0002"),
            Entry(LogKinds.Ran, "switch.turn_off", Hour(8), instructionId: "inst0002"),
            Entry(LogKinds.Ran, "switch.turn_on", Hour(7), entityId: "switch.other"),
            Entry(LogKinds.Ran, "switch.turn_off", Hour(8), entityId: "switch.other"));

        Assert.Empty(LoggedRunTime.Runs(entries, Instruction, Device, FromUtc, NowUtc));
    }

    [Fact]
    public void ATurnOffWithNoTurnOn_CountsNothing()
    {
        var entries = NewestFirst(Entry(LogKinds.Ran, "switch.turn_off", Hour(8)));

        Assert.Empty(LoggedRunTime.Runs(entries, Instruction, Device, FromUtc, NowUtc));
    }

    [Fact]
    public void Runs_KeepsEachRunOnItsOwn()
    {
        var entries = NewestFirst(
            Entry(LogKinds.Ran, "switch.turn_on", Hour(7)),
            Entry(LogKinds.Ran, "switch.turn_off", Hour(8)),
            Entry(LogKinds.Ran, "switch.turn_on", Hour(9)),
            Entry(LogKinds.Ran, "switch.turn_off", Hour(10)));

        var runs = LoggedRunTime.Runs(entries, Instruction, Device, FromUtc, NowUtc);

        Assert.Equal([new TimeBlock(Hour(7), Hour(8)), new TimeBlock(Hour(9), Hour(10))], runs);
    }

    static DateTimeOffset Hour(int hour, int minute = 0)
    {
        return new DateTimeOffset(2026, 11, 6, hour, minute, 0, TimeSpan.Zero);
    }

    static LogEntry Entry(
        string kind,
        string service,
        DateTimeOffset atUtc,
        string instructionId = Instruction,
        string entityId = Device)
    {
        return new LogEntry
        {
            TimeUtc = atUtc,
            Kind = kind,
            InstructionId = instructionId,
            EntityId = entityId,
            Service = service,
            Message = "test"
        };
    }

    // The action log keeps the newest entry first, so the tests write entries in time order and reverse them.
    static List<LogEntry> NewestFirst(params LogEntry[] oldestFirst)
    {
        return oldestFirst.Reverse().ToList();
    }
}
