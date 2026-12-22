using System.Text.Json;
using Grubbling.Inventory;
using Grubbling.Web;
using Xunit;

namespace Grubbling.Tests.Web;

// The view is what the page downloads on every poll and every click, so a big home must keep it small.
public sealed class InventoryViewTests
{
    // The run of a real home had about 350 groups. The page should not need much more than 300 KB for it.
    [Fact]
    public void Of_StaysUnder300Kb_ForARunOf350Groups()
    {
        var run = new InventoryRun
        {
            Status = InventoryStatus.Done,
            Groups = Enumerable.Range(0, 350).Select(Group).ToList(),
            Facts = new InventoryFacts(2682, [], [], [], [])
        };

        var view = InventoryView.Of(run, aiReady: true, busy: false);
        var json = JsonSerializer.Serialize(view, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.InRange(json.Length, 1, 300_000);
        Assert.Equal(350, view.OpenCount);
    }

    static InventoryGroup Group(int number)
    {
        var id = $"light.living_room_lamp_{number}";
        return new InventoryGroup
        {
            Title = $"The living room lamp number {number}",
            Area = "Living room",
            Use = number % 3 == 0 ? "On 21 h this week, mostly 01–04, 2.1 kW" : null,
            MainEntityId = id,
            Entities =
            [
                new GroupEntity(id, $"Living room lamp {number}"),
                new GroupEntity($"sensor.lamp_power_{number}", $"Living room lamp {number} power"),
                new GroupEntity($"sensor.lamp_energy_{number}", $"Living room lamp {number} energy")
            ],
            Suggestion = new InventorySuggestion
            {
                Nicknames = ["lamp", "the big lamp"],
                PowerKw = number % 3 == 0 ? 0.06m : null,
                Note = number % 5 == 0 ? "Lights the living room corner." : null
            },
            Reason = "Only one lamp in the corner of the living room"
        };
    }
}
