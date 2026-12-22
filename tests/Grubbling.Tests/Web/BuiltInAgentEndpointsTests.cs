using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The built-in agents over HTTP, through the real app. The model the page saves is the one the list shows.
public sealed class BuiltInAgentEndpointsTests
{
    const string ConfiguredModelName = "From configuration · test-model";

    [Fact]
    public async Task List_Returns200_WithTheFiveJobs_AndTheirShape()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/agents/built-in");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("llm-test-key", text);

        var jobs = JsonDocument.Parse(text).RootElement;
        Assert.Equal(5, jobs.GetArrayLength());
        Assert.Equal("Plan", jobs[0].GetProperty("job").GetString());
        Assert.Equal("Day plan", jobs[0].GetProperty("name").GetString());
        Assert.Equal("#instructions", jobs[0].GetProperty("link").GetString());
        Assert.Equal(JsonValueKind.Null, jobs[0].GetProperty("modelId").ValueKind);
        Assert.Equal(ConfiguredModelName, jobs[0].GetProperty("modelName").GetString());
        Assert.Equal(JsonValueKind.Null, jobs[0].GetProperty("lastRunUtc").ValueKind);
        Assert.Equal("Not run yet", jobs[0].GetProperty("lastRunText").GetString());
    }

    [Fact]
    public async Task ChangingAJobsModel_ThroughTheSameSave_ShowsInTheList()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var modelId = await DraftModelIdAsync(client);

        var save = await client.PutAsJsonAsync("/api/ai-jobs", new { draftModelId = modelId, planModelId = modelId });
        var jobs = await client.GetFromJsonAsync<JsonElement>("/api/agents/built-in");

        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        Assert.Equal(modelId, jobs[0].GetProperty("modelId").GetString());
        Assert.Equal(ConfiguredModelName, jobs[0].GetProperty("modelName").GetString());
        Assert.Equal(JsonValueKind.Null, jobs[1].GetProperty("modelId").ValueKind);
    }

    static async Task<string?> DraftModelIdAsync(HttpClient client)
    {
        var providers = await client.GetFromJsonAsync<JsonElement>("/api/providers");
        return providers.GetProperty("jobs").GetProperty("draftModelId").GetString();
    }
}
