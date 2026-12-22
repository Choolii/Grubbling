using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Prices;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PriceFixtures;

namespace Grubbling.Tests.Web;

public sealed class PriceRecipeEndpointsTests
{
    [Fact]
    public async Task Learn_ReturnsOk_WithThePreview()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(LearnReplies.Lists("1")));
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/prices/learn", new { entityId = PlannerRig.Sensor });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("ok").GetBoolean());
        Assert.Equal(48, body.GetProperty("preview").GetProperty("slotCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("error").ValueKind);
    }

    [Fact]
    public async Task Learn_ReturnsOkFalse_WithTheReason_WhenTheAnswersDoNotPass()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", "still not json"));
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/prices/learn", new { entityId = PlannerRig.Sensor });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("error").GetString()));
    }

    [Fact]
    public async Task Learn_Returns404_ForUnknownEntity()
    {
        await using var rig = new PlannerRig();
        rig.Routes["/api/states/sensor.nope"] = new FakeRoute(HttpStatusCode.NotFound, "{}");
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/prices/learn", new { entityId = "sensor.nope" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Learn_Returns503_WhenNoAiProviderIsSet()
    {
        await using var rig = new PlannerRig();
        var store = rig.Get<ProviderStore>();
        var model = await store.GetForJobAsync(AiJob.Learn) ?? throw new InvalidOperationException("No learning model.");
        await store.DeleteModelAsync(model.Id);
        using var client = rig.App.CreateClient();

        var response = await client.PostAsJsonAsync("/api/prices/learn", new { entityId = PlannerRig.Sensor });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task SaveSensor_WithAPassingRecipe_SavesIt_AndGivesItsDescriptionOnThePrices()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        using var client = rig.App.CreateClient();
        var recipe = ParseRecipe(LearnReplies.Lists("1"));

        var saved = await client.PutAsJsonAsync("/api/home/price-sensor", new { entityId = PlannerRig.Sensor, recipe });
        var prices = await client.GetFromJsonAsync<JsonElement>("/api/prices");

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(recipe.Description, prices.GetProperty("recipeDescription").GetString());
    }

    [Fact]
    public async Task SaveSensor_RefusesARecipeThatFailsTheProof_AndSavesNothing()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(900m), PlannerRig.Day(1200m));
        using var client = rig.App.CreateClient();
        var recipe = ParseRecipe(LearnReplies.Lists("1"));

        var saved = await client.PutAsJsonAsync("/api/home/price-sensor", new { entityId = PlannerRig.Sensor, recipe });
        var home = await rig.Get<HomeStore>().LoadAsync();

        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
        Assert.Null(home.PriceRecipe);
    }

    [Fact]
    public async Task SaveSensor_WithoutARecipe_UsesTheDefaultRecipe()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(PlannerRig.Day(0.90m), PlannerRig.Day(1.20m));
        using var client = rig.App.CreateClient();

        var saved = await client.PutAsJsonAsync("/api/home/price-sensor", new { entityId = PlannerRig.Sensor });
        var status = await client.GetFromJsonAsync<JsonElement>("/api/status");

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(PriceRecipe.Default().Description, status.GetProperty("priceRecipeDescription").GetString());
    }

    [Fact]
    public async Task OnlineLookupSetting_IsOffByDefault_AndRoundTripsThroughTheApi()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var before = await client.GetFromJsonAsync<JsonElement>("/api/home");
        var turnedOn = await client.PutAsJsonAsync("/api/prices/online-lookup", new { allow = true });
        var on = await client.GetFromJsonAsync<JsonElement>("/api/home");
        await client.PutAsJsonAsync("/api/prices/online-lookup", new { allow = false });
        var off = await client.GetFromJsonAsync<JsonElement>("/api/home");

        Assert.False(before.GetProperty("allowOnlineLookup").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, turnedOn.StatusCode);
        Assert.True(on.GetProperty("allowOnlineLookup").GetBoolean());
        Assert.False(off.GetProperty("allowOnlineLookup").GetBoolean());
    }

    [Fact]
    public async Task Status_ShowsThePriceNotice_UntilItIsDismissed()
    {
        await using var rig = new PlannerRig();
        rig.Get<PriceNotices>().Show("Price reading updated", "success");
        using var client = rig.App.CreateClient();

        var before = await client.GetFromJsonAsync<JsonElement>("/api/status");
        var notice = before.GetProperty("priceNotice");
        var dismissed = await client.PostAsync($"/api/prices/notice/{notice.GetProperty("id").GetString()}/dismiss", null);
        var after = await client.GetFromJsonAsync<JsonElement>("/api/status");

        Assert.Equal("Price reading updated", notice.GetProperty("text").GetString());
        Assert.Equal(HttpStatusCode.NoContent, dismissed.StatusCode);
        Assert.Equal(JsonValueKind.Null, after.GetProperty("priceNotice").ValueKind);
    }

    static PriceRecipe ParseRecipe(string json)
    {
        return JsonSerializer.Deserialize<PriceRecipe>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("The test recipe is empty.");
    }
}
