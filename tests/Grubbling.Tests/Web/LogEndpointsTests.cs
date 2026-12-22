using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Executor;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class LogEndpointsTests
{
    [Fact]
    public async Task GetLog_ReturnsNewestFirst()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var log = factory.Services.GetRequiredService<ActionLog>();
        await log.AddAsync(Entry("first"));
        await log.AddAsync(Entry("second"));

        var entries = await client.GetFromJsonAsync<JsonElement>("/api/log");

        var messages = entries.EnumerateArray().Select(entry => entry.GetProperty("message").GetString()).ToList();
        Assert.Equal(["second", "first"], messages);
    }

    [Fact]
    public async Task GetLog_HonoursTheLimit()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var log = factory.Services.GetRequiredService<ActionLog>();
        await log.AddAsync(Entry("first"));
        await log.AddAsync(Entry("second"));
        await log.AddAsync(Entry("third"));

        var entries = await client.GetFromJsonAsync<JsonElement>("/api/log?limit=2");

        Assert.Equal(2, entries.GetArrayLength());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("3001")]
    [InlineData("-1")]
    public async Task GetLog_Returns400_WhenLimitIsOutOfRange(string limit)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/log?limit={limit}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetLog_Returns400_WhenLimitIsNotANumber()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/log?limit=many");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetOverrides_ListsOverridesThatAreStillActive()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var overrides = factory.Services.GetRequiredService<OverrideTracker>();
        await overrides.StartOverrideAsync("switch.floor_heat", DateTimeOffset.UtcNow.AddHours(1));
        await overrides.StartOverrideAsync("switch.water_heater", DateTimeOffset.UtcNow.AddMinutes(-1));

        var body = await client.GetFromJsonAsync<JsonElement>("/api/overrides");

        var item = Assert.Single(body.EnumerateArray());
        Assert.Equal("switch.floor_heat", item.GetProperty("entityId").GetString());
    }

    [Fact]
    public async Task DeleteOverride_Returns204_AndTheOverrideIsGone()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var overrides = factory.Services.GetRequiredService<OverrideTracker>();
        await overrides.StartOverrideAsync("switch.floor_heat", DateTimeOffset.UtcNow.AddHours(1));

        var deleted = await client.DeleteAsync("/api/overrides/switch.floor_heat");
        var body = await client.GetFromJsonAsync<JsonElement>("/api/overrides");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(body.EnumerateArray());
    }

    [Fact]
    public async Task DeleteOverride_Returns404_WhenThereIsNoOverride()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.DeleteAsync("/api/overrides/switch.nope");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Executor_IsRegisteredInTheApp()
    {
        await using var factory = CreateFactory();

        // The app starts with the first client. Resolving the runner then checks that every dependency is registered.
        factory.CreateClient();
        var runner = factory.Services.GetRequiredService<ServiceRunner>();

        Assert.NotNull(runner);
    }

    static LogEntry Entry(string message)
    {
        return new LogEntry
        {
            TimeUtc = DateTimeOffset.UtcNow,
            Kind = LogKinds.Ran,
            Message = message
        };
    }

    static GrubblingAppFactory CreateFactory()
    {
        return new GrubblingAppFactory(HttpStatusCode.OK, "[]");
    }
}
