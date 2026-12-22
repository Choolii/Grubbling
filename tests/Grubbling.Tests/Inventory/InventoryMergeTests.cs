using Grubbling.Inventory;
using Xunit;

namespace Grubbling.Tests.Inventory;

// The answers of several calls become one result. A new answer never undoes an approved group.
public sealed class InventoryMergeTests
{
    [Fact]
    public void Merge_JoinsTheGroupsInOrder_AndCapsConcernsAndQuestions()
    {
        var first = Result(groups: ["switch.floor_heat"], concerns: 15, questions: 3);
        var second = Result(groups: ["light.kitchen"], concerns: 15, questions: 3);

        var merged = InventoryMerge.Merge([first, second]);

        Assert.Equal(["switch.floor_heat", "light.kitchen"], merged.Groups.Select(group => group.MainEntityId));
        Assert.Equal(InventoryReader.MaxConcerns, merged.Concerns.Count);
        Assert.Equal(InventoryReader.MaxQuestions, merged.Questions.Count);
    }

    [Fact]
    public void WithoutApproved_DropsANewGroupThatNamesAnApprovedDevice()
    {
        var approved = new List<InventoryGroup>
        {
            new() { Title = "Floor", MainEntityId = "switch.floor_heat", Entities = [new GroupEntity("switch.floor_heat", "Floor heating")], Approved = true }
        };
        var groups = Result(groups: ["switch.floor_heat"], questions: 0).Groups
            .Concat(Result(groups: ["light.kitchen"], questions: 0).Groups)
            .ToList();

        var kept = InventoryMerge.WithoutApproved(approved, groups);

        Assert.Equal(["light.kitchen"], kept.Select(group => group.MainEntityId));
    }

    static InventoryResult Result(string[] groups, int concerns = 0, int questions = 0)
    {
        return new InventoryResult(
            groups.Select(entityId => new ResultGroup(entityId, [entityId], entityId, new InventorySuggestion(), "reason")).ToList(),
            Enumerable.Range(0, concerns).Select(index => new EntityText([], $"Concern {index}")).ToList(),
            Enumerable.Range(0, questions).Select(index => new EntityText([], $"Question {index}")).ToList());
    }
}
