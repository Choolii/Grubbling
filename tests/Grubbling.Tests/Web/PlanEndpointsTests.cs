using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Executor;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class PlanEndpointsTests
{
    [Fact]
    public async Task GetPlan_ListsWaitingActions_SoonestFirst()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var plan = factory.Services.GetRequiredService<PlanQueue>();
        await plan.ReplaceForInstructionAsync("inst0001", [
            Planned("inst0001", DateTimeOffset.UtcNow.AddHours(2), "later"),
            Planned("inst0001", DateTimeOffset.UtcNow.AddHours(1), "sooner")
        ]);

        var body = await client.GetFromJsonAsync<JsonElement>("/api/plan");

        var reasons = body.EnumerateArray().Select(item => item.GetProperty("reason").GetString()).ToList();
        Assert.Equal(["sooner", "later"], reasons);
    }

    [Fact]
    public async Task GetPlan_IsEmpty_WhenNothingIsPlanned()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/plan");

        Assert.Empty(body.EnumerateArray());
    }

    static PlannedAction Planned(string instructionId, DateTimeOffset atUtc, string reason)
    {
        return new PlannedAction
        {
            InstructionId = instructionId,
            AtUtc = atUtc,
            Service = "switch.turn_on",
            EntityId = "switch.floor_heat",
            Reason = reason
        };
    }
}
