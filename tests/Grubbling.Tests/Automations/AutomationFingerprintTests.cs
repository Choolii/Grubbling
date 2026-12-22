using System.Text.Json.Nodes;
using Grubbling.Automations;
using Xunit;

namespace Grubbling.Tests.Automations;

public sealed class AutomationFingerprintTests
{
    [Fact]
    public void Of_IsTheSame_WhenTheKeysComeInADifferentOrder()
    {
        var first = JsonNode.Parse("""{"alias":"A","mode":"single","actions":[{"action":"switch.turn_on","target":{"entity_id":"x"}}]}""")!.AsObject();
        var second = JsonNode.Parse("""{"actions":[{"target":{"entity_id":"x"},"action":"switch.turn_on"}],"mode":"single","alias":"A"}""")!.AsObject();

        Assert.Equal(AutomationFingerprint.Of(first), AutomationFingerprint.Of(second));
    }

    [Fact]
    public void Of_IgnoresOnlyTheId_WhichHomeAssistantAdds()
    {
        var written = JsonNode.Parse("""{"id":"grubbling_abc12345","alias":"A","mode":"single"}""")!.AsObject();
        var stored = JsonNode.Parse("""{"id":"grubbling_abc12345","alias":"A","mode":"single"}""")!.AsObject();

        Assert.Equal(AutomationFingerprint.Of(written), AutomationFingerprint.Of(stored));
    }

    [Fact]
    public void Of_ChangesWhenATopLevelKeyIsAdded_ByHand()
    {
        // A key the user added in Home Assistant is a change. Only the id is ignored.
        var written = JsonNode.Parse("""{"id":"grubbling_abc12345","alias":"A","mode":"single"}""")!.AsObject();
        var edited = JsonNode.Parse("""{"id":"grubbling_abc12345","alias":"A","mode":"single","variables":{"x":1}}""")!.AsObject();

        Assert.NotEqual(AutomationFingerprint.Of(written), AutomationFingerprint.Of(edited));
    }

    [Fact]
    public void Of_ChangesWhenAnActionChanges()
    {
        var original = JsonNode.Parse("""{"alias":"A","actions":[{"action":"switch.turn_on"}]}""")!.AsObject();
        var edited = JsonNode.Parse("""{"alias":"A","actions":[{"action":"switch.turn_off"}]}""")!.AsObject();

        Assert.NotEqual(AutomationFingerprint.Of(original), AutomationFingerprint.Of(edited));
    }

    [Fact]
    public void Of_ChangesWhenAKeyIsMissing()
    {
        // A key that Home Assistant dropped is a change, not something to ignore.
        var full = JsonNode.Parse("""{"alias":"A","description":"note","actions":[]}""")!.AsObject();
        var missing = JsonNode.Parse("""{"alias":"A","actions":[]}""")!.AsObject();

        Assert.NotEqual(AutomationFingerprint.Of(full), AutomationFingerprint.Of(missing));
    }

    [Fact]
    public void Of_IsTheSame_ForANumberWrittenWithMoreZeros()
    {
        // 20.50 and 20.5 are the same value, so a change of spelling is not a change to the automation.
        var written = JsonNode.Parse("""{"alias":"A","conditions":[{"above":20.5}]}""")!.AsObject();
        var stored = JsonNode.Parse("""{"alias":"A","conditions":[{"above":20.50}]}""")!.AsObject();

        Assert.Equal(AutomationFingerprint.Of(written), AutomationFingerprint.Of(stored));
    }

    [Fact]
    public void Of_IsTheSame_ForAWholeNumberWrittenAsADecimal()
    {
        var written = JsonNode.Parse("""{"alias":"A","conditions":[{"below":20}]}""")!.AsObject();
        var stored = JsonNode.Parse("""{"alias":"A","conditions":[{"below":20.0}]}""")!.AsObject();

        Assert.Equal(AutomationFingerprint.Of(written), AutomationFingerprint.Of(stored));
    }

    // The builder makes the "for" wait from ints in code, not from parsed JSON. Reading those used to throw.
    [Fact]
    public void Of_ReadsAnIntBuiltInCode_TheSameAsTheSameNumberFromHomeAssistant()
    {
        var built = new JsonObject { ["alias"] = "A", ["for"] = new JsonObject { ["minutes"] = 2 } };
        var stored = JsonNode.Parse("""{"alias":"A","for":{"minutes":2.0}}""")!.AsObject();

        Assert.Equal(AutomationFingerprint.Of(built), AutomationFingerprint.Of(stored));
    }
}
