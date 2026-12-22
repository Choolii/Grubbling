using Grubbling.HomeAssistant;
using Xunit;

namespace Grubbling.Tests.HomeAssistant;

// The context of an event says what caused it: its parent, and the user if a person did it. The automation's name is read too.
public sealed class SwitchContextParsingTests
{
    const string StateChangedWithParent = """
        {
          "id": 1,
          "type": "event",
          "event": {
            "event_type": "state_changed",
            "data": {
              "entity_id": "switch.garage_plug",
              "old_state": { "entity_id": "switch.garage_plug", "state": "off", "attributes": {}, "last_changed": "2026-11-06T10:00:00+00:00" },
              "new_state": { "entity_id": "switch.garage_plug", "state": "on", "attributes": {}, "last_changed": "2026-11-06T10:05:00+00:00" }
            },
            "context": { "id": "01JCHILD", "parent_id": "01JPARENT", "user_id": null }
          }
        }
        """;

    const string StateChangedByPerson = """
        {
          "id": 1,
          "type": "event",
          "event": {
            "event_type": "state_changed",
            "data": {
              "entity_id": "switch.garage_plug",
              "old_state": { "entity_id": "switch.garage_plug", "state": "off", "attributes": {}, "last_changed": "2026-11-06T10:00:00+00:00" },
              "new_state": { "entity_id": "switch.garage_plug", "state": "on", "attributes": {}, "last_changed": "2026-11-06T10:05:00+00:00" }
            },
            "context": { "id": "01JPERSON", "parent_id": null, "user_id": "owner-id" }
          }
        }
        """;

    const string AutomationTriggered = """
        {
          "id": 2,
          "type": "event",
          "event": {
            "event_type": "automation_triggered",
            "data": {
              "name": "Morning coffee",
              "entity_id": "automation.morning_coffee",
              "item_id": "morningcoffee1"
            },
            "context": { "id": "01JRUN", "parent_id": null, "user_id": null }
          }
        }
        """;

    [Fact]
    public void TryParseStateChange_ReadsTheParentOfTheContext()
    {
        var change = HomeAssistantEvents.TryParseStateChange(StateChangedWithParent);

        Assert.NotNull(change);
        Assert.Equal("01JCHILD", change.ContextId);
        Assert.Equal("01JPARENT", change.ParentId);
        Assert.Null(change.UserId);
    }

    [Fact]
    public void TryParseStateChange_ReadsTheUserOfTheContext()
    {
        var change = HomeAssistantEvents.TryParseStateChange(StateChangedByPerson);

        Assert.NotNull(change);
        Assert.Equal("owner-id", change.UserId);
        Assert.Null(change.ParentId);
    }

    [Fact]
    public void TryParseAutomationFired_ReadsTheAutomationsName()
    {
        var fired = HomeAssistantEvents.TryParseAutomationFired(AutomationTriggered);

        Assert.NotNull(fired);
        Assert.Equal("Morning coffee", fired.Name);
        Assert.Equal("morningcoffee1", fired.AutomationId);
        Assert.Equal("01JRUN", fired.ContextId);
    }
}
