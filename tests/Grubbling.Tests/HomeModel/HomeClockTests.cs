using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.HomeModel;

public sealed class HomeClockTests
{
    static readonly DateTimeOffset NowUtc = new(2026, 11, 6, 10, 0, 0, TimeSpan.Zero);

    const string StockholmJson = "{\"time_zone\":\"Europe/Stockholm\"}";

    [Fact]
    public async Task LocalNowAsync_ConvertsUtcToTheHomeTimeZone()
    {
        var (clock, _) = Create(new FakeRoute(HttpStatusCode.OK, StockholmJson));

        var localNow = await clock.LocalNowAsync();

        Assert.Equal(NowUtc, localNow);
        Assert.Equal(TimeSpan.FromHours(1), localNow.Offset);
        Assert.Equal(11, localNow.Hour);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "config error")]
    [InlineData(HttpStatusCode.OK, "{\"time_zone\":\"Mars/Olympus\"}")]
    [InlineData(HttpStatusCode.OK, "{}")]
    public async Task LocalNowAsync_UsesUtc_WhenNoZoneCanBeRead(HttpStatusCode status, string body)
    {
        var (clock, _) = Create(new FakeRoute(status, body));

        var localNow = await clock.LocalNowAsync();

        Assert.Equal(TimeSpan.Zero, localNow.Offset);
        Assert.Equal(NowUtc, localNow);
    }

    [Fact]
    public async Task ToLocalAsync_ConvertsAnyMomentToTheHomeTimeZone()
    {
        var (clock, _) = Create(new FakeRoute(HttpStatusCode.OK, StockholmJson));

        var local = await clock.ToLocalAsync(NowUtc.AddHours(3));

        Assert.Equal(14, local.Hour);
        Assert.Equal(TimeSpan.FromHours(1), local.Offset);
    }

    [Fact]
    public async Task TryLocalNowAsync_IsNull_BeforeAnyZoneHasBeenRead()
    {
        // The executor must not guess the time, so a UTC clock is not handed out here.
        var (clock, _) = Create(new FakeRoute(HttpStatusCode.InternalServerError, "down"));

        Assert.Null(await clock.TryLocalNowAsync());
    }

    [Fact]
    public async Task TryLocalNowAsync_ReturnsTheLocalTime_WhenTheZoneIsKnown()
    {
        var (clock, _) = Create(new FakeRoute(HttpStatusCode.OK, StockholmJson));

        var local = await clock.TryLocalNowAsync();

        Assert.NotNull(local);
        Assert.Equal(11, local.Value.Hour);
    }

    [Fact]
    public async Task AFailedRead_AfterAGoodOne_KeepsTheZone()
    {
        var time = new ManualTimeProvider(NowUtc);
        var (clock, _) = Create(
            new FakeRoute((HttpStatusCode.OK, StockholmJson), (HttpStatusCode.InternalServerError, "down")),
            time);
        await clock.TryLocalNowAsync();

        // The remembered zone has expired, so the next call reads Home Assistant, and that read fails.
        time.Now = NowUtc.AddHours(2);
        var local = await clock.TryLocalNowAsync();

        Assert.NotNull(local);
        Assert.Equal(TimeSpan.FromHours(1), local.Value.Offset);
    }

    [Fact]
    public async Task TheZone_IsReadOnceAnHour()
    {
        var time = new ManualTimeProvider(NowUtc);
        var (clock, handler) = Create(new FakeRoute(HttpStatusCode.OK, StockholmJson), time);

        await clock.TryLocalNowAsync();
        time.Now = NowUtc.AddMinutes(59);
        await clock.TryLocalNowAsync();
        Assert.Single(handler.Calls, call => call == "GET /api/config");

        time.Now = NowUtc.AddMinutes(61);
        await clock.TryLocalNowAsync();
        Assert.Equal(2, handler.Calls.Count(call => call == "GET /api/config"));
    }

    static (HomeClock Clock, FakeHttpHandler Handler) Create(FakeRoute configRoute, ManualTimeProvider? time = null)
    {
        var routes = new Dictionary<string, FakeRoute> { ["/api/config"] = configRoute };
        var handler = new FakeHttpHandler(HttpStatusCode.OK, "[]", routes);
        var homeAssistant = new HomeAssistantClient(new HttpClient(handler), TestSettings.For("unused"));
        var clock = new HomeClock(homeAssistant, time ?? new ManualTimeProvider(NowUtc), new ZoneMemory(), NullLogger<HomeClock>.Instance);

        return (clock, handler);
    }
}
