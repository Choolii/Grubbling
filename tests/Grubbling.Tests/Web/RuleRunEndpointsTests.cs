using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Checks;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class RuleRunEndpointsTests
{
    static readonly DateTimeOffset Morning = new(2026, 11, 6, 5, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task GetRuleRuns_ReturnsNewestFirst()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var store = factory.Services.GetRequiredService<RuleRunStore>();
        await store.AddAsync(Run("abc12345", Morning, "ctx1"));
        await store.AddAsync(Run("abc12345", Morning.AddDays(1), "ctx2"));

        var runs = await client.GetFromJsonAsync<JsonElement>("/api/rule-runs?instructionId=abc12345");

        var contexts = runs.EnumerateArray().Select(run => run.GetProperty("contextId").GetString()).ToList();
        Assert.Equal(["ctx2", "ctx1"], contexts);
    }

    [Fact]
    public async Task GetRuleRuns_OnlyReturnsTheRunsOfThatRule()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var store = factory.Services.GetRequiredService<RuleRunStore>();
        await store.AddAsync(Run("abc12345", Morning, "ctx1"));
        await store.AddAsync(Run("other", Morning, "ctx2"));

        var runs = await client.GetFromJsonAsync<JsonElement>("/api/rule-runs?instructionId=abc12345");

        var run = Assert.Single(runs.EnumerateArray());
        Assert.Equal("abc12345", run.GetProperty("instructionId").GetString());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("401")]
    [InlineData("many")]
    public async Task GetRuleRuns_Returns400_WhenLimitIsOutOfRange(string limit)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/rule-runs?limit={limit}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RestoreAutomation_Returns404_WhenThereIsNoSuchInstruction()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/instructions/abc12345/automation/restore", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    static RuleRun Run(string instructionId, DateTimeOffset firedUtc, string contextId)
    {
        return new RuleRun
        {
            InstructionId = instructionId,
            FiredUtc = firedUtc,
            ContextId = contextId
        };
    }

    static GrubblingAppFactory CreateFactory()
    {
        return new GrubblingAppFactory(HttpStatusCode.OK, "[]");
    }
}
