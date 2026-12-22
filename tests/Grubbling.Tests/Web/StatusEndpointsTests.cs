using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Tests.Fakes;
using Grubbling.Web;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class StatusEndpointsTests
{
    [Fact]
    public async Task GetStatus_ReportsDryRunAndTheDefaultAi_ByDefault()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/status");

        Assert.True(body.GetProperty("dryRun").GetBoolean());
        Assert.Equal("From configuration", body.GetProperty("ai").GetProperty("name").GetString());
        Assert.Equal("test-model", body.GetProperty("ai").GetProperty("model").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("priceSensor").ValueKind);
    }

    [Fact]
    public async Task GetStatus_AiIsNull_WhenNoProviderIsSet()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]")
        {
            ChangeSettings = settings => settings.LlmModel = string.Empty
        };
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/status");

        Assert.Equal(JsonValueKind.Null, body.GetProperty("ai").ValueKind);
    }

    [Fact]
    public async Task GetStatus_LearnAiIsNull_WhenLearningUsesTheDraftingModel()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/status");

        Assert.Equal(JsonValueKind.Null, body.GetProperty("learnAi").ValueKind);
    }

    [Fact]
    public async Task GetStatus_LearnAiNamesTheLearningModel_WhenItDiffers()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var store = factory.Services.GetRequiredService<ProviderStore>();
        var learning = await store.AddProviderWithModelAsync("Learner", "http://learn.test/v1", "learn-model");
        var draft = await store.GetForJobAsync(AiJob.Draft);
        await store.SetJobsAsync(draft!.Id, learning.Id);

        var body = await client.GetFromJsonAsync<JsonElement>("/api/status");

        Assert.Equal("test-model", body.GetProperty("ai").GetProperty("model").GetString());
        Assert.Equal("Learner", body.GetProperty("learnAi").GetProperty("name").GetString());
        Assert.Equal("learn-model", body.GetProperty("learnAi").GetProperty("model").GetString());
    }

    [Fact]
    public async Task GetStatus_ShowsThePriceSensor_WhenOneIsSet()
    {
        await using var rig = new PlannerRig();
        await rig.Get<HomeStore>().SetPriceSensorAsync(PlannerRig.Sensor);
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/status");

        Assert.Equal(PlannerRig.Sensor, body.GetProperty("priceSensor").GetString());
    }

    [Fact]
    public async Task GetStatus_ReportsTheHomeTimeZone()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/status");

        Assert.Equal("Europe/Stockholm", body.GetProperty("timeZone").GetString());
    }

    [Fact]
    public async Task GetStatus_TimeZoneIsNull_WhenHomeAssistantGivesNoZone()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/status");

        Assert.Equal(JsonValueKind.Null, body.GetProperty("timeZone").ValueKind);
    }

    [Fact]
    public async Task GetStatus_ReportsTheAddonVersion()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/status");

        Assert.Equal(StatusEndpoints.AddonVersion(), body.GetProperty("version").GetString());
    }

    [Theory]
    [InlineData("0.13.2+ff0b15778eed", "0.13.2")]
    [InlineData("0.13.2", "0.13.2")]
    public void VersionWithoutRevision_DropsTheSourceRevision(string informational, string expected)
    {
        Assert.Equal(expected, StatusEndpoints.VersionWithoutRevision(informational));
    }
}
