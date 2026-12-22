using Grubbling.Attention;
using Grubbling.Disk;
using Grubbling.Executor;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Disk;

// When the user hears about the disk, and that the warning reaches the Home tab.
public sealed class DiskWarningTests
{
    static readonly DateOnly Today = new(2026, 11, 6);

    [Theory]
    [InlineData(89.9, 89.0, false)]
    [InlineData(90.0, 89.0, true)]
    [InlineData(80.0, 75.0, true)] // Five points in a day.
    [InlineData(80.1, 75.1, true)]
    [InlineData(80.0, 75.1, false)]
    [InlineData(74.0, 40.0, false)] // A big rise, but there is plenty of room.
    public void AFullDisk_OrABigRise_IsToldAbout(double used, double yesterday, bool warns)
    {
        Assert.Equal(warns, DiskWarning.For(Reading(0, used), [Reading(-1, yesterday)]) is not null);
    }

    [Fact]
    public void TheWarning_SaysHowFullAndWhereToLook()
    {
        Assert.StartsWith("The disk is 94.9% full, with 3.2 GB free. Old backups", DiskWarning.For(Reading(0, 94.9), []));
        Assert.StartsWith("The disk went from 85.3% to 93.9% full in a day, with 3.2 GB free.", DiskWarning.For(Reading(0, 93.9), [Reading(-1, 85.3)]));
    }

    // A disk that was full long before the warning existed has no warned day, so it is told about at once.
    [Fact]
    public void ADiskThatStaysFull_IsToldAboutOnceAWeek()
    {
        Assert.NotNull(DiskWarning.For(Reading(0, 95), [Reading(-1, 95)]));
        Assert.Null(DiskWarning.For(Reading(0, 95), [Reading(-6, 95, warned: true), Reading(-1, 95)]));
        Assert.NotNull(DiskWarning.For(Reading(0, 95), [Reading(-7, 95, warned: true), Reading(-1, 95)]));
    }

    [Fact]
    public void ABigRise_IsToldAbout_EvenSoonAfterAWarning()
    {
        Assert.NotNull(DiskWarning.For(Reading(0, 94), [Reading(-3, 95, warned: true), Reading(-1, 86)]));
    }

    // A rise over days without readings may be slow growth.
    [Fact]
    public void WithoutYesterdaysReading_OrADiskThatCannotBeRead_ThereIsNoRise()
    {
        Assert.Null(DiskWarning.For(Reading(0, 85), [Reading(-2, 70)]));
        Assert.Null(DiskWarning.For(new StorageReading(Today, null, null, null, null), [Reading(-1, 70)]));
    }

    [Fact]
    public async Task TheWarning_IsOnTheHomeTab_AndIsRemembered()
    {
        await using var rig = new AgentRig();
        var daily = rig.Get<StorageDaily>();

        await daily.KeepAsync(Reading(0, 95), default);
        await daily.KeepAsync(Reading(1, 95), default);

        var entry = Assert.Single(await rig.Get<ActionLog>().ListAsync(ActionLog.MaxEntries), entry => entry.Kind == LogKinds.Warning);
        var view = await rig.Get<AttentionBuilder>().BuildAsync(default);
        Assert.Equal(entry.Message, Assert.Single(view.Problems).Message);
        Assert.Equal([true, false], (await rig.Get<StorageHistory>().ListAsync()).Select(reading => reading.Warned));
    }

    static StorageReading Reading(int day, double used, bool warned = false)
    {
        return new StorageReading(Today.AddDays(day), used, 3.2, null, null) { Warned = warned };
    }
}
