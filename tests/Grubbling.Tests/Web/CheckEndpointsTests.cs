using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Checks;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class CheckEndpointsTests
{
    static readonly DateTimeOffset Deadline = new(2026, 11, 5, 5, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task GetChecks_ReturnsNewestFirst()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var store = factory.Services.GetRequiredService<GoalCheckStore>();
        await store.AddAsync(Check("abc12345", Deadline));
        await store.AddAsync(Check("abc12345", Deadline.AddDays(1)));

        var checks = await client.GetFromJsonAsync<JsonElement>("/api/checks?instructionId=abc12345");

        var deadlines = checks.EnumerateArray().Select(check => check.GetProperty("deadlineUtc").GetDateTimeOffset()).ToList();
        Assert.Equal([Deadline.AddDays(1), Deadline], deadlines);
    }

    [Fact]
    public async Task GetChecks_OnlyReturnsTheChecksOfThatGoal()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var store = factory.Services.GetRequiredService<GoalCheckStore>();
        await store.AddAsync(Check("abc12345", Deadline));
        await store.AddAsync(Check("other", Deadline));

        var checks = await client.GetFromJsonAsync<JsonElement>("/api/checks?instructionId=abc12345");

        var check = Assert.Single(checks.EnumerateArray());
        Assert.Equal("abc12345", check.GetProperty("instructionId").GetString());
    }

    [Fact]
    public async Task GetChecks_HonoursTheLimit()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var store = factory.Services.GetRequiredService<GoalCheckStore>();
        for (var day = 0; day < 3; day++)
        {
            await store.AddAsync(Check("abc12345", Deadline.AddDays(day)));
        }

        var checks = await client.GetFromJsonAsync<JsonElement>("/api/checks?instructionId=abc12345&limit=2");

        Assert.Equal(2, checks.GetArrayLength());
    }

    [Fact]
    public async Task GetChecks_ReturnsNoMoreThanThirtyByDefault()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var store = factory.Services.GetRequiredService<GoalCheckStore>();
        for (var day = 0; day < 31; day++)
        {
            await store.AddAsync(Check("abc12345", Deadline.AddDays(day)));
        }

        var checks = await client.GetFromJsonAsync<JsonElement>("/api/checks?instructionId=abc12345");

        Assert.Equal(30, checks.GetArrayLength());
    }

    [Fact]
    public async Task GetChecks_Returns400_WhenInstructionIdIsMissing()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/checks");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("401")]
    [InlineData("many")]
    public async Task GetChecks_Returns400_WhenLimitIsOutOfRange(string limit)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/checks?instructionId=abc12345&limit={limit}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    static GoalCheck Check(string instructionId, DateTimeOffset deadline)
    {
        return new GoalCheck
        {
            InstructionId = instructionId,
            EntityId = "switch.water_heater",
            DeadlineUtc = deadline,
            WindowStartUtc = deadline.AddDays(-1),
            NeededHours = 2m,
            RanHours = 2m,
            Met = true,
            CheckedUtc = deadline.AddMinutes(10)
        };
    }

    static GrubblingAppFactory CreateFactory()
    {
        return new GrubblingAppFactory(HttpStatusCode.OK, "[]");
    }
}
