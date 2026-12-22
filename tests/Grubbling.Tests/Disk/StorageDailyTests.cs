using Grubbling.Disk;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Disk;

// The daily reading is taken once per day of the home's zone. Reading the history is heavy, so a second pass on the same
// day reads nothing.
public sealed class StorageDailyTests : IAsyncDisposable
{
    readonly AgentRig rig = new();

    [Fact]
    public async Task ReadsOnceForTheDay_AndAgainTheNextDay()
    {
        var daily = rig.Get<StorageDaily>();

        await daily.RecordDueAsync(AgentRig.Zone, CancellationToken.None);
        await daily.RecordDueAsync(AgentRig.Zone, CancellationToken.None);

        Assert.Equal(1, StatesReads());
        Assert.Single(await rig.Get<StorageHistory>().ListAsync());

        rig.Time.Now = rig.Time.Now.AddDays(1);
        await daily.RecordDueAsync(AgentRig.Zone, CancellationToken.None);

        Assert.Equal(2, StatesReads());
        Assert.Equal(2, (await rig.Get<StorageHistory>().ListAsync()).Count);
    }

    // 23:30 UTC on the 5th is 00:30 on the 6th in Stockholm, so the reading is for the 6th, the home's day.
    [Fact]
    public async Task TheDayIsTheHomesDay_NotTheServersDay()
    {
        rig.Time.Now = new DateTimeOffset(2026, 11, 5, 23, 30, 0, TimeSpan.Zero);

        await rig.Get<StorageDaily>().RecordDueAsync(AgentRig.Zone, CancellationToken.None);

        var reading = Assert.Single(await rig.Get<StorageHistory>().ListAsync());
        Assert.Equal(new DateOnly(2026, 11, 6), reading.Date);
    }

    int StatesReads()
    {
        return rig.App.HomeHandler.Calls.Count(call => call == "GET /api/states");
    }

    public async ValueTask DisposeAsync()
    {
        await rig.DisposeAsync();
    }
}
