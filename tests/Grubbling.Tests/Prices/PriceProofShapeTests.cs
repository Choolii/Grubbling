using System.Text.Json;
using Grubbling.Prices;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PriceFixtures;

namespace Grubbling.Tests.Prices;

// The shape checks of a recipe: what each shape needs, and which services a recipe may call with which data.
public sealed class PriceProofShapeTests
{
    // The Nord Pool integration offers one service that answers with a response. It names the fields that service takes.
    static readonly SensorServices NordPool = new(
        "nordpool",
        [new ResponseService("get_prices_for_date", "{}", new HashSet<string> { "config_entry", "date", "areas" })]);

    [Fact]
    public void FindShapeProblem_AcceptsAGoodObjectList()
    {
        var recipe = ListRecipe(ListPart("raw_today", "start", "end", "value"));

        Assert.Null(PriceProof.FindShapeProblem(recipe, NordPool));
    }

    [Fact]
    public void FindShapeProblem_RefusesAnObjectListWithoutLists()
    {
        Assert.Equal("objectList needs at least one list", PriceProof.FindShapeProblem(ListRecipe(), NordPool));
    }

    [Fact]
    public void FindShapeProblem_RefusesAListWithoutAnAttribute()
    {
        var recipe = ListRecipe(ListPart(" ", "start", "end", "value"));

        Assert.Equal("every list needs an attribute name", PriceProof.FindShapeProblem(recipe, NordPool));
    }

    [Fact]
    public void FindShapeProblem_RefusesSlotsWithNeitherAnEndNorALength()
    {
        var recipe = ListRecipe(ListPart("raw_today", "start", null, "value", slotMinutes: 0));

        Assert.Equal("fields need an endField, or a slotMinutes above 0", PriceProof.FindShapeProblem(recipe, NordPool));
    }

    [Fact]
    public void FindShapeProblem_RefusesAKeyedPatternWithoutTheHour()
    {
        var recipe = new PriceRecipe
        {
            Shape = PriceShapes.KeyedByHour,
            Description = "Prices per hour.",
            KeyedByHour = new KeyedByHourShape { TodayPattern = "price_today" }
        };

        Assert.Equal("keyedByHour needs a todayPattern with {HH} in it", PriceProof.FindShapeProblem(recipe, NordPool));
    }

    [Fact]
    public void FindShapeProblem_RefusesAServiceTheSensorsIntegrationDoesNotOffer()
    {
        var problem = PriceProof.FindShapeProblem(ParseRecipe(LearnReplies.OtherService), NordPool);

        Assert.Contains("light.turn_on is not a service of this sensor's integration", problem);
    }

    [Fact]
    public void FindShapeProblem_AcceptsTheServiceTheIntegrationOffers()
    {
        Assert.Null(PriceProof.FindShapeProblem(ParseRecipe(LearnReplies.NordPoolService), NordPool));
    }

    [Fact]
    public void FindShapeProblem_RefusesDataKeysThatAreNotFieldsOfTheService()
    {
        // A key the service does not describe could send anything, so the recipe is refused.
        var recipe = ParseRecipe(LearnReplies.NordPoolService);
        recipe.ServiceResponse!.Data["entity_id"] = JsonSerializer.SerializeToElement("sensor.other");

        var problem = PriceProof.FindShapeProblem(recipe, NordPool);

        Assert.Contains("the data for nordpool.get_prices_for_date has a key that is not one of its fields", problem);
    }

    [Fact]
    public void FindShapeProblem_RefusesAFactorOfZeroOrLess()
    {
        var recipe = ListRecipe(ListPart("raw_today", "start", "end", "value"));
        recipe.Factor = 0m;

        Assert.Equal("factor must be above 0", PriceProof.FindShapeProblem(recipe, NordPool));
    }

    [Fact]
    public void FindShapeProblem_RefusesABlankDescription()
    {
        var recipe = ListRecipe(ListPart("raw_today", "start", "end", "value"));
        recipe.Description = " ";

        Assert.Equal("description needs one plain sentence", PriceProof.FindShapeProblem(recipe, NordPool));
    }

    [Fact]
    public void FindShapeProblem_RefusesAShapeItDoesNotKnow()
    {
        var recipe = ListRecipe(ListPart("raw_today", "start", "end", "value"));
        recipe.Shape = "table";

        Assert.Equal("shape must be objectList, keyedByHour or serviceResponse", PriceProof.FindShapeProblem(recipe, NordPool));
    }

    static PriceRecipe ParseRecipe(string json)
    {
        return JsonSerializer.Deserialize<PriceRecipe>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("The test recipe is empty.");
    }
}
