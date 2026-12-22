using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Llm;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class ProviderEndpointsTests
{
    // The drafting model gets this key and address from the test configuration (see TestSettings).
    const string SavedKey = "llm-test-key";
    const string SavedAddress = "http://llm.test/v1";

    [Fact]
    public async Task List_ShowsTheProvidersTheirModelsAndTheJobs_WithoutAnyKey()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/providers");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(SavedKey, text);
        Assert.DoesNotContain("apiKey", text);

        var body = JsonDocument.Parse(text).RootElement;
        var provider = body.GetProperty("providers")[0];
        Assert.True(provider.GetProperty("hasKey").GetBoolean());
        Assert.Equal(SavedAddress, provider.GetProperty("baseUrl").GetString());
        Assert.Equal(120, provider.GetProperty("timeoutSeconds").GetInt32());

        var model = provider.GetProperty("models")[0];
        Assert.Equal("test-model", model.GetProperty("model").GetString());
        Assert.Equal(model.GetProperty("id").GetString(), body.GetProperty("jobs").GetProperty("draftModelId").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("jobs").GetProperty("learnModelId").ValueKind);
    }

    [Fact]
    public async Task Add_ReturnsTheProviderWithoutItsKey_ButSavesTheKey()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/providers", new
        {
            name = "Ollama",
            baseUrl = "http://ollama.test:11434/v1",
            apiKey = "new-secret"
        });
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("new-secret", text);
        var body = JsonDocument.Parse(text).RootElement;
        Assert.True(body.GetProperty("hasKey").GetBoolean());

        var saved = await Store(factory).GetAsync(body.GetProperty("id").GetString()!);
        Assert.Equal("new-secret", saved!.ApiKey);
    }

    [Fact]
    public async Task Add_Returns400_WhenNameIsBlank()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/providers", new { name = " ", baseUrl = SavedAddress });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Name", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Add_Returns400_WhenAddressIsNotAWebAddress()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/providers", new { name = "Bad", baseUrl = "localhost:11434/v1" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Update_WithoutKey_KeepsTheSavedKey()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var id = await DefaultProviderIdAsync(factory);

        var response = await client.PutAsJsonAsync($"/api/providers/{id}", new { name = "Renamed", baseUrl = SavedAddress });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(SavedKey, (await Store(factory).GetAsync(id))!.ApiKey);
    }

    [Fact]
    public async Task Update_WithEmptyKey_RemovesTheSavedKey()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var id = await DefaultProviderIdAsync(factory);

        var response = await client.PutAsJsonAsync($"/api/providers/{id}", new { name = "Local", baseUrl = SavedAddress, apiKey = string.Empty });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.False(body.GetProperty("hasKey").GetBoolean());
        Assert.Null((await Store(factory).GetAsync(id))!.ApiKey);
    }

    [Fact]
    public async Task Update_ChangingTheAddress_WithoutKey_RemovesTheSavedKey()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var id = await DefaultProviderIdAsync(factory);

        await client.PutAsJsonAsync($"/api/providers/{id}", new { name = "Moved", baseUrl = "http://other.test/v1" });

        Assert.Null((await Store(factory).GetAsync(id))!.ApiKey);
    }

    [Fact]
    public async Task Update_Returns404_ForUnknownId()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync("/api/providers/missing1", new { name = "Any", baseUrl = SavedAddress });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Delete_Returns204_ThenNotFound_AndRemovesTheModelsToo()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var id = await DefaultProviderIdAsync(factory);

        var deleted = await client.DeleteAsync($"/api/providers/{id}");
        var deletedAgain = await client.DeleteAsync($"/api/providers/{id}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
        Assert.Empty((await Store(factory).LoadAsync()).Models);
    }

    [Fact]
    public async Task AddProvider_AddTwoModels_SetTheJobs_AndTheListShowsThem()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var added = await client.PostAsJsonAsync("/api/providers", new { name = "Ollama", baseUrl = "http://ollama.test:11434/v1" });
        var providerId = (await added.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;

        var small = await AddModelAsync(client, providerId, new { model = "llama-small" });
        var large = await AddModelAsync(client, providerId, new { model = "llama-large", temperature = 0.2, reasoningEffort = "high", speed = "flex" });

        var jobs = await client.PutAsJsonAsync("/api/ai-jobs", new { draftModelId = small, learnModelId = large });
        Assert.Equal(HttpStatusCode.OK, jobs.StatusCode);

        var text = await (await client.GetAsync("/api/providers")).Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(text).RootElement;
        Assert.DoesNotContain(SavedKey, text);
        Assert.Equal(small, body.GetProperty("jobs").GetProperty("draftModelId").GetString());
        Assert.Equal(large, body.GetProperty("jobs").GetProperty("learnModelId").GetString());

        var provider = ProviderNamed(body, providerId);
        var models = provider.GetProperty("models").EnumerateArray().ToList();
        Assert.Equal(2, models.Count);
        var largeView = models.Single(model => model.GetProperty("id").GetString() == large);
        Assert.Equal(0.2, largeView.GetProperty("temperature").GetDouble());
        Assert.Equal("high", largeView.GetProperty("reasoningEffort").GetString());
        Assert.Equal("flex", largeView.GetProperty("speed").GetString());
    }

    [Fact]
    public async Task AddModel_Returns404_ForUnknownProvider()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/providers/missing1/models", new { model = "any" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("{\"model\":\"any\",\"reasoningEffort\":\"extreme\"}", "Reasoning level")]
    [InlineData("{\"model\":\"any\",\"speed\":\"fast\"}", "Speed must be")]
    [InlineData("{\"model\":\" \"}", "Model is empty")]
    [InlineData("{\"model\":\"any\",\"temperature\":3}", "Temperature must be")]
    [InlineData("{\"model\":\"any\",\"priceIn\":-1}", "Price in")]
    [InlineData("{\"model\":\"any\",\"priceOut\":-0.5}", "Price out")]
    public async Task AddModel_Returns400_WithTheFieldNamed(string json, string message)
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var id = await DefaultProviderIdAsync(factory);
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await client.PostAsync($"/api/providers/{id}/models", content);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(message, body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task AddModel_SavesAndReturnsItsPrices()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var providerId = await DefaultProviderIdAsync(factory);

        var modelId = await AddModelAsync(client, providerId, new { model = "priced", priceIn = 0.15, priceOut = 0.6 });

        var text = await (await client.GetAsync("/api/providers")).Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(text).RootElement;
        var model = ProviderNamed(body, providerId).GetProperty("models").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == modelId);
        Assert.Equal(0.15m, model.GetProperty("priceIn").GetDecimal());
        Assert.Equal(0.6m, model.GetProperty("priceOut").GetDecimal());
    }

    [Fact]
    public async Task UpdateModel_ChangesItsSettings_AndReturnsThem()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var modelId = await DraftModelIdAsync(factory);

        var response = await client.PutAsJsonAsync($"/api/models/{modelId}", new { model = "test-model-2", reasoningEffort = "minimal" });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("test-model-2", body.GetProperty("model").GetString());
        Assert.Equal("minimal", body.GetProperty("reasoningEffort").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("speed").ValueKind);
    }

    [Fact]
    public async Task UpdateModel_Returns404_ForUnknownId()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync("/api/models/missing1", new { model = "any" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeleteModel_Returns204_ThenNotFound()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var modelId = await DraftModelIdAsync(factory);

        var deleted = await client.DeleteAsync($"/api/models/{modelId}");
        var deletedAgain = await client.DeleteAsync($"/api/models/{modelId}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
    }

    [Fact]
    public async Task SetJobs_Returns400_ForAnUnknownModel()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var modelId = await DraftModelIdAsync(factory);

        var response = await client.PutAsJsonAsync("/api/ai-jobs", new { draftModelId = modelId, learnModelId = "missing1" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null((await Store(factory).LoadAsync()).Jobs.LearnModelId);
    }

    [Fact]
    public async Task SetJobs_SavesTheDailyReviewModel_AndTheListShowsIt()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var providerId = (await Store(factory).LoadAsync()).Providers[0].Id;
        var reviewing = await AddModelAsync(client, providerId, new { model = "review-model" });
        var draft = await DraftModelIdAsync(factory);

        var response = await client.PutAsJsonAsync("/api/ai-jobs", new { draftModelId = draft, reviewModelId = reviewing });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var jobs = (await client.GetFromJsonAsync<JsonElement>("/api/providers")).GetProperty("jobs");
        Assert.Equal(reviewing, jobs.GetProperty("reviewModelId").GetString());
    }

    [Fact]
    public async Task SetJobs_SavesTheDayPlanModel_AndTheListShowsIt()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var providerId = (await Store(factory).LoadAsync()).Providers[0].Id;
        var planning = await AddModelAsync(client, providerId, new { model = "plan-model" });
        var draft = await DraftModelIdAsync(factory);

        var response = await client.PutAsJsonAsync("/api/ai-jobs", new { draftModelId = draft, planModelId = planning });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var jobs = (await client.GetFromJsonAsync<JsonElement>("/api/providers")).GetProperty("jobs");
        Assert.Equal(planning, jobs.GetProperty("planModelId").GetString());
    }

    [Fact]
    public async Task Test_ReturnsOk_WithTheReply_AndTheModelsName()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        factory.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("{\"ok\": true}"));
        using var client = factory.CreateClient();
        var modelId = await DraftModelIdAsync(factory);

        var response = await client.PostAsync($"/api/models/{modelId}/test", null);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("ok").GetBoolean());
        Assert.Equal("{\"ok\": true}", body.GetProperty("reply").GetString());
        Assert.True(body.GetProperty("seconds").GetDouble() >= 0);
        Assert.Contains("\"model\":\"test-model\"", factory.LlmHandler.Body);
    }

    [Fact]
    public async Task Test_ReturnsNotOk_WithTheReason_WhenTheProviderRefuses()
    {
        // A failed test is still an answer. It comes back with status 200, so the panel can show the reason.
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        factory.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.Unauthorized, "{\"error\":\"invalid key\"}");
        using var client = factory.CreateClient();
        var modelId = await DraftModelIdAsync(factory);

        var response = await client.PostAsync($"/api/models/{modelId}/test", null);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.Contains("401", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Test_ReturnsNotOk_WhenNoAnswerComesInTime()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        await factory.UseDefaultProviderTimeoutAsync(5);
        factory.LlmHandler.NeverAnswers = true;
        var modelId = await DraftModelIdAsync(factory);

        var response = await client.PostAsync($"/api/models/{modelId}/test", null);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.Equal("No answer within 5 seconds.", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Test_Returns404_ForUnknownModel()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/models/missing1/test", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AvailableModels_ListsTheServersModels_SortedAndSentWithTheKey()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        factory.LlmRoutes["/v1/models"] = new FakeRoute(HttpStatusCode.OK, "{\"data\":[{\"id\":\"b-model\"},{\"id\":\"a-model\"}]}");
        using var client = factory.CreateClient();
        var id = await DefaultProviderIdAsync(factory);

        var response = await client.GetAsync($"/api/providers/{id}/available-models");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var names = body.GetProperty("models").EnumerateArray().Select(name => name.GetString()).ToList();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("ok").GetBoolean());
        Assert.Equal(new[] { "a-model", "b-model" }, names);
        Assert.Equal("Bearer " + SavedKey, factory.LlmHandler.Authorization);
        Assert.Equal("/v1/models", factory.LlmHandler.Path);
    }

    [Fact]
    public async Task AvailableModels_ReturnsNotOk_WithTheReason_WhenTheServerRefuses()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        factory.LlmRoutes["/v1/models"] = new FakeRoute(HttpStatusCode.Unauthorized, "{\"error\":\"invalid key\"}");
        using var client = factory.CreateClient();
        var id = await DefaultProviderIdAsync(factory);

        var response = await client.GetAsync($"/api/providers/{id}/available-models");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.Contains("401", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task AvailableModels_Returns404_ForUnknownProvider()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/providers/missing1/available-models");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task OldDefaultRoute_IsGone()
    {
        await using var factory = new GrubblingAppFactory(HttpStatusCode.OK, "[]");
        using var client = factory.CreateClient();
        var id = await DefaultProviderIdAsync(factory);

        var response = await client.PostAsync($"/api/providers/{id}/default", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    static async Task<string> AddModelAsync(HttpClient client, string providerId, object form)
    {
        var response = await client.PostAsJsonAsync($"/api/providers/{providerId}/models", form);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("id").GetString()!;
    }

    static JsonElement ProviderNamed(JsonElement list, string id)
    {
        return list.GetProperty("providers").EnumerateArray().Single(provider => provider.GetProperty("id").GetString() == id);
    }

    // The factory starts the app on first use, so the store is read only after the client has been created.
    static ProviderStore Store(GrubblingAppFactory factory)
    {
        return factory.Services.GetRequiredService<ProviderStore>();
    }

    // The app seeds one provider with one model from the test configuration. Its provider is the only one.
    static async Task<string> DefaultProviderIdAsync(GrubblingAppFactory factory)
    {
        var data = await Store(factory).LoadAsync();
        return data.Providers.Single().Id;
    }

    static async Task<string> DraftModelIdAsync(GrubblingAppFactory factory)
    {
        var draft = await Store(factory).GetForJobAsync(AiJob.Draft);
        return draft!.Id;
    }
}
