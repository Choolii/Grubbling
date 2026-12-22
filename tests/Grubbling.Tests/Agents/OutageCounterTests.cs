using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class OutageCounterTests
{
    static readonly DateTimeOffset Start = new(2026, 11, 6, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NineteenChanges_AreNotAnOutage()
    {
        var counter = new OutageCounter();

        for (var index = 0; index < 19; index++)
        {
            Assert.Null(counter.NoteChange(Id(index), Start));
        }
    }

    [Fact]
    public void TwentyChangesInTenMinutes_AreOneOutage_WithTheCount()
    {
        var counter = new OutageCounter();
        for (var index = 0; index < 19; index++)
        {
            counter.NoteChange(Id(index), Start);
        }

        Assert.Equal(20, counter.NoteChange("sensor.last", Start));
        Assert.Null(counter.NoteChange("sensor.more", Start));
    }

    // Changes older than ten minutes no longer count, so spread out changes never add up to an outage.
    [Fact]
    public void ChangesSpreadOverMoreThanTenMinutes_DoNotAddUp()
    {
        var counter = new OutageCounter();
        for (var index = 0; index < 19; index++)
        {
            counter.NoteChange(Id(index), Start);
        }

        Assert.Null(counter.NoteChange("sensor.late", Start.AddMinutes(11)));
    }

    // The count is under twenty for a while after the outage, and a new outage within half an hour is not said again.
    [Fact]
    public void NoSecondOutage_WithinTheQuietTime()
    {
        var counter = new OutageCounter();
        Publish(counter, Start);

        Assert.Null(counter.NoteChange("sensor.late", Start.AddMinutes(11)));
        for (var index = 0; index < 19; index++)
        {
            Assert.Null(counter.NoteChange(Id(index), Start.AddMinutes(20)));
        }
    }

    [Fact]
    public void ASecondOutage_AfterTheQuietTime_IsSaidAgain()
    {
        var counter = new OutageCounter();
        Publish(counter, Start);
        counter.NoteChange("sensor.late", Start.AddMinutes(11));

        var later = Start.AddMinutes(45);
        for (var index = 0; index < 19; index++)
        {
            counter.NoteChange(Id(index), later);
        }

        Assert.Equal(20, counter.NoteChange("sensor.last", later));
    }

    // One device that drops out again and again is one entity, so it is not an outage.
    [Fact]
    public void OneEntityThatFlaps_IsNotAnOutage()
    {
        var counter = new OutageCounter();

        for (var index = 0; index < 50; index++)
        {
            Assert.Null(counter.NoteChange("sensor.flapping", Start.AddSeconds(index)));
        }
    }

    static string Id(int index)
    {
        return $"sensor.device_{index}";
    }

    static void Publish(OutageCounter counter, DateTimeOffset at)
    {
        for (var index = 0; index < OutageCounter.Limit; index++)
        {
            counter.NoteChange(Id(index), at);
        }
    }
}
