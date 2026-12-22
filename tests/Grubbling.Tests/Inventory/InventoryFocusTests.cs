using Grubbling.Inventory;
using Xunit;

namespace Grubbling.Tests.Inventory;

// The groups are sorted on the server: the ones worth a look first, the ones with only a name folded away.
public sealed class InventoryFocusTests
{
    [Fact]
    public void Split_PutsAGroupWithOnlyANicknameInTheRest()
    {
        var groups = new List<InventoryGroup> { Group("Lamp", new InventorySuggestion { Nicknames = ["lamp"] }) };

        var result = InventoryFocus.Split(groups, [], []);

        Assert.Empty(result.Focus);
        Assert.Equal("Lamp", Assert.Single(result.Rest).Group.Title);
    }

    [Fact]
    public void Split_IsWorthALook_ForEachThingWorthSuggesting()
    {
        var groups = new List<InventoryGroup>
        {
            Group("Power", new InventorySuggestion { PowerKw = 1m }),
            Group("Shift", new InventorySuggestion { CanShift = true }),
            Group("Protected", new InventorySuggestion { IsProtected = true }),
            Group("Note", new InventorySuggestion { Note = "Heats the floor." }),
            Group("Plain", new InventorySuggestion { Nicknames = ["plain"], Note = "  " })
        };

        var result = InventoryFocus.Split(groups, [], []);

        Assert.Equal(["Power", "Note", "Protected", "Shift"], result.Focus.Select(item => item.Group.Title));
        Assert.Equal(["Plain"], result.Rest.Select(item => item.Group.Title));
    }

    [Fact]
    public void Split_IsWorthALook_WhenAQuestionOrAConcernNamesItsEntity_OrItHasMeasuredPower()
    {
        var groups = new List<InventoryGroup>
        {
            Group("Asked", new InventorySuggestion(), "switch.asked"),
            Group("Warned", new InventorySuggestion(), "switch.warned"),
            Group("Measured", new InventorySuggestion(), "switch.measured", use: "On 3 h this week, 1.5 kW"),
            Group("Quiet", new InventorySuggestion(), "switch.quiet", use: "Not on this week")
        };
        var questions = new List<EntityText> { new(["switch.asked"], "What is it?") };
        var concerns = new List<EntityText> { new(["switch.warned"], "Silent.") };

        var result = InventoryFocus.Split(groups, questions, concerns);

        Assert.Equal(["Asked", "Measured", "Warned"], result.Focus.Select(item => item.Group.Title));
        Assert.Equal(["Quiet"], result.Rest.Select(item => item.Group.Title));
    }

    [Fact]
    public void Split_SortsQuestionsFirst_ThenMeasuredPowerHighestFirst_ThenTitle()
    {
        var groups = new List<InventoryGroup>
        {
            Group("Zed", new InventorySuggestion { Note = "n" }),
            Group("Alpha", new InventorySuggestion { Note = "n" }),
            Group("Strong", new InventorySuggestion(), "switch.strong", use: "On 1 h this week, 2.5 kW"),
            Group("Weak", new InventorySuggestion(), "switch.weak", use: "On 1 h this week, 0.4 kW"),
            Group("Asked", new InventorySuggestion { Note = "n" }, "switch.asked")
        };
        var questions = new List<EntityText> { new(["switch.asked"], "What is it?") };

        var result = InventoryFocus.Split(groups, questions, []);

        Assert.Equal(["Asked", "Strong", "Weak", "Alpha", "Zed"], result.Focus.Select(item => item.Group.Title));
    }

    [Fact]
    public void Split_KeepsEachGroupsPlaceInTheRun_AndSetsDecidedGroupsApart()
    {
        var groups = new List<InventoryGroup>
        {
            Group("Done", new InventorySuggestion { PowerKw = 1m }),
            Group("Open", new InventorySuggestion { PowerKw = 1m }),
            Group("Plain", new InventorySuggestion())
        };
        groups[0].Approved = true;

        var result = InventoryFocus.Split(groups, [], []);

        Assert.Equal([1], result.Focus.Select(item => item.Index));
        Assert.Equal([2], result.Rest.Select(item => item.Index));
        Assert.Equal([0], result.Decided.Select(item => item.Index));
    }

    static InventoryGroup Group(string title, InventorySuggestion suggestion, string? entityId = null, string? use = null)
    {
        var id = entityId ?? $"light.{title.ToLowerInvariant()}";
        return new InventoryGroup
        {
            Title = title,
            Use = use,
            MainEntityId = id,
            Entities = [new GroupEntity(id, title)],
            Suggestion = suggestion
        };
    }
}
