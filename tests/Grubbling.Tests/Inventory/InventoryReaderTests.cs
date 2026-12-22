using Grubbling.Inventory;
using Xunit;

namespace Grubbling.Tests.Inventory;

// The AI's answer for the inventory, checked by code. Nothing the AI wrote is shown unchecked.
public sealed class InventoryReaderTests
{
    static readonly HashSet<string> Known = ["switch.floor_heat", "light.kitchen", "sensor.outdoor"];

    const string FloorHeatReply = """
        {
          "groups": [
            {
              "title": "The floor heating",
              "entityIds": ["switch.floor_heat"],
              "mainEntityId": "switch.floor_heat",
              "suggestion": { "room": null, "nicknames": ["floor"], "canShift": true, "powerKw": 1.2, "isProtected": null, "note": "Warms the bathroom." },
              "reason": "Draws 1.2 kW when on"
            }
          ],
          "concerns": [ { "entityIds": ["sensor.outdoor"], "text": "The outdoor sensor is silent." } ],
          "questions": [ { "entityIds": ["switch.floor_heat"], "text": "How long does the floor take to warm?" } ]
        }
        """;

    [Fact]
    public void Read_GivesGroupsConcernsAndQuestions_ForAGoodAnswer()
    {
        var result = InventoryReader.Read(FloorHeatReply, Known, out var problem);

        Assert.NotNull(result);
        Assert.Equal(string.Empty, problem);
        var group = Assert.Single(result.Groups);
        Assert.Equal("The floor heating", group.Title);
        Assert.Equal(["switch.floor_heat"], group.EntityIds);
        Assert.Equal("switch.floor_heat", group.MainEntityId);
        Assert.Equal(["floor"], group.Suggestion.Nicknames);
        Assert.True(group.Suggestion.CanShift);
        Assert.Equal(1.2m, group.Suggestion.PowerKw);
        Assert.Equal("Warms the bathroom.", group.Suggestion.Note);
        Assert.Equal("The outdoor sensor is silent.", Assert.Single(result.Concerns).Text);
        Assert.Equal("How long does the floor take to warm?", Assert.Single(result.Questions).Text);
    }

    [Fact]
    public void Read_DropsEntityIdsTheInputDidNotHold()
    {
        var reply = """{"groups":[{"title":"Floor","entityIds":["switch.floor_heat","switch.made_up"],"mainEntityId":"switch.floor_heat"}]}""";

        var result = InventoryReader.Read(reply, Known, out _);

        Assert.Equal(["switch.floor_heat"], Assert.Single(result!.Groups).EntityIds);
    }

    [Fact]
    public void Read_DropsAGroupWithNoKnownEntity()
    {
        var reply = """{"groups":[{"title":"Ghost","entityIds":["switch.made_up"],"mainEntityId":"switch.made_up"}]}""";

        var result = InventoryReader.Read(reply, Known, out _);

        Assert.Empty(result!.Groups);
    }

    [Fact]
    public void Read_UsesTheFirstEntityAsMain_WhenTheMainIsNotInTheGroup()
    {
        var reply = """{"groups":[{"title":"Floor","entityIds":["switch.floor_heat"],"mainEntityId":"light.kitchen"}]}""";

        var result = InventoryReader.Read(reply, Known, out _);

        Assert.Equal("switch.floor_heat", Assert.Single(result!.Groups).MainEntityId);
    }

    // A power draw is kept only between zero and 50 kW, and the profile's own check must pass too.
    [Theory]
    [InlineData("80")]
    [InlineData("0")]
    [InlineData("-1")]
    public void Read_DropsAPowerDrawOutsideZeroTo50(string powerKw)
    {
        var reply = "{\"groups\":[{\"title\":\"Floor\",\"entityIds\":[\"switch.floor_heat\"],\"mainEntityId\":\"switch.floor_heat\",\"suggestion\":{\"powerKw\":" + powerKw + "}}]}";

        var result = InventoryReader.Read(reply, Known, out _);

        Assert.Null(Assert.Single(result!.Groups).Suggestion.PowerKw);
    }

    [Fact]
    public void Read_CutsLongTexts()
    {
        var title = new string('t', 200);
        var note = new string('n', 500);
        var reason = new string('r', 500);
        var concern = new string('c', 500);
        var reply = $$"""{"groups":[{"title":"{{title}}","entityIds":["switch.floor_heat"],"mainEntityId":"switch.floor_heat","suggestion":{"note":"{{note}}"},"reason":"{{reason}}"}],"concerns":[{"entityIds":["sensor.outdoor"],"text":"{{concern}}"}]}""";

        var result = InventoryReader.Read(reply, Known, out _);

        var group = Assert.Single(result!.Groups);
        Assert.Equal(InventoryReader.MaxTitleLength, group.Title.Length);
        Assert.Equal(InventoryReader.MaxTextLength, group.Suggestion.Note!.Length);
        Assert.Equal(InventoryReader.MaxTextLength, group.Reason.Length);
        Assert.Equal(InventoryReader.MaxTextLength, Assert.Single(result.Concerns).Text.Length);
    }

    [Fact]
    public void Read_CapsGroupsConcernsQuestionsAndNicknames()
    {
        var group = """{"title":"Floor","entityIds":["switch.floor_heat"],"mainEntityId":"switch.floor_heat","suggestion":{"nicknames":["a1","a2","a3","a4","a5","a6"]}}""";
        var groups = string.Join(",", Enumerable.Repeat(group, InventoryReader.MaxGroups + 1));
        var texts = string.Join(",", Enumerable.Range(0, InventoryReader.MaxConcerns + 1).Select(index => $$"""{"entityIds":["sensor.outdoor"],"text":"Concern {{index}}"}"""));
        var questions = string.Join(",", Enumerable.Range(0, InventoryReader.MaxQuestions + 1).Select(index => $$"""{"entityIds":["sensor.outdoor"],"text":"Question {{index}}"}"""));
        var reply = $$"""{"groups":[{{groups}}],"concerns":[{{texts}}],"questions":[{{questions}}]}""";

        var result = InventoryReader.Read(reply, Known, out _);

        Assert.Equal(InventoryReader.MaxGroups, result!.Groups.Count);
        Assert.Equal(InventoryReader.MaxConcerns, result.Concerns.Count);
        Assert.Equal(InventoryReader.MaxQuestions, result.Questions.Count);
        Assert.Equal(InventoryReader.MaxNicknames, result.Groups[0].Suggestion.Nicknames!.Count);
    }

    [Fact]
    public void Read_SaysItIsNotJson_WhenTheReplyIsText()
    {
        var result = InventoryReader.Read("Here is my answer, in words.", Known, out var problem);

        Assert.Null(result);
        Assert.NotEmpty(problem);
    }

    [Fact]
    public void Read_SaysTheReplyIsEmpty_WhenThereIsNothing()
    {
        var result = InventoryReader.Read("   ", Known, out var problem);

        Assert.Null(result);
        Assert.Equal("the reply is empty", problem);
    }
}
