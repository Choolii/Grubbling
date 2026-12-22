using Grubbling.HomeModel;
using Grubbling.Inventory;
using Xunit;

namespace Grubbling.Tests.Inventory;

// An approved suggestion adds to the profile. What the user already set is kept, and a suggestion never takes protection away.
public sealed class SuggestionMergeTests
{
    [Fact]
    public void Apply_AddsNicknames_AndKeepsTheUsersOwn()
    {
        var profile = new DeviceProfile { EntityId = "switch.floor_heat", Nicknames = ["Bathroom heat"] };

        var merged = SuggestionMerge.Apply(profile, new InventorySuggestion { Nicknames = ["floor", "bathroom heat"] });

        Assert.Equal("Bathroom heat, floor", string.Join(", ", merged.Nicknames));
    }

    [Fact]
    public void Apply_KeepsTheUsersOwnRoom_AndFillsABlankOne()
    {
        var kept = SuggestionMerge.Apply(
            new DeviceProfile { EntityId = "switch.floor_heat", Room = "Workshop" },
            new InventorySuggestion { Room = "Bathroom" });
        var filled = SuggestionMerge.Apply(
            new DeviceProfile { EntityId = "switch.floor_heat" },
            new InventorySuggestion { Room = "Bathroom" });

        Assert.Equal("Workshop", kept.Room);
        Assert.Equal("Bathroom", filled.Room);
    }

    [Fact]
    public void Apply_KeepsTheUsersOwnPowerDraw()
    {
        var profile = new DeviceProfile { EntityId = "switch.floor_heat", PowerKw = 2.5m };

        var merged = SuggestionMerge.Apply(profile, new InventorySuggestion { PowerKw = 1.2m });

        Assert.Equal(2.5m, merged.PowerKw);
    }

    [Fact]
    public void Apply_FillsAPowerDraw_WhenTheUserHasNone()
    {
        var merged = SuggestionMerge.Apply(new DeviceProfile { EntityId = "switch.floor_heat" }, new InventorySuggestion { PowerKw = 1.2m });

        Assert.Equal(1.2m, merged.PowerKw);
    }

    // A "no" from the AI must not unprotect a lock whose protection is the default.
    [Fact]
    public void Apply_NeverTakesProtectionAway_AndAddsItWhenSuggested()
    {
        var unprotected = SuggestionMerge.Apply(
            new DeviceProfile { EntityId = "lock.garage" },
            new InventorySuggestion { IsProtected = false });
        var protectedNow = SuggestionMerge.Apply(
            new DeviceProfile { EntityId = "switch.freezer" },
            new InventorySuggestion { IsProtected = true });

        Assert.Null(unprotected.IsProtected);
        Assert.True(protectedNow.IsProtected);
    }

    [Fact]
    public void Apply_SetsTheNote_WhenThereIsNoNoteYet()
    {
        var merged = SuggestionMerge.Apply(new DeviceProfile { EntityId = "switch.floor_heat" }, new InventorySuggestion { Note = "Warms the bathroom." });

        Assert.Equal("Warms the bathroom.", merged.Notes);
    }

    [Fact]
    public void Apply_AddsTheNoteOnANewLine_AndDoesNotRepeatIt()
    {
        var profile = new DeviceProfile { EntityId = "switch.floor_heat", Notes = "Our floor." };

        var added = SuggestionMerge.Apply(profile, new InventorySuggestion { Note = "Warms the bathroom." });
        var again = SuggestionMerge.Apply(added, new InventorySuggestion { Note = "Warms the bathroom." });

        Assert.Equal("Our floor.\nWarms the bathroom.", again.Notes);
    }
}
