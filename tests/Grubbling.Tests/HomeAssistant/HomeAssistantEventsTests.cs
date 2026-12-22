using Grubbling.HomeAssistant;
using Xunit;

namespace Grubbling.Tests.HomeAssistant;

// The socket itself is not tested here. These tests cover the messages, which are the part that can be wrong.
public sealed class HomeAssistantEventsTests
{
    // The shape Home Assistant sends for a state_changed event.
    const string StateChangedJson = """
        {
          "id": 1,
          "type": "event",
          "event": {
            "event_type": "state_changed",
            "data": {
              "entity_id": "switch.floor_heat",
              "old_state": {
                "entity_id": "switch.floor_heat",
                "state": "off",
                "attributes": { "friendly_name": "Floor heating" },
                "last_changed": "2026-11-06T09:55:00.123456+00:00",
                "last_updated": "2026-11-06T09:55:00.123456+00:00",
                "context": { "id": "01JOLD", "parent_id": null, "user_id": null }
              },
              "new_state": {
                "entity_id": "switch.floor_heat",
                "state": "on",
                "attributes": { "friendly_name": "Floor heating" },
                "last_changed": "2026-11-06T10:00:00.654321+00:00",
                "last_updated": "2026-11-06T10:00:00.654321+00:00",
                "context": { "id": "01JNEW", "parent_id": null, "user_id": "abc" }
              }
            },
            "origin": "LOCAL",
            "time_fired": "2026-11-06T10:00:00.654321+00:00",
            "context": { "id": "01JNEW", "parent_id": null, "user_id": "abc" }
          }
        }
        """;

    [Fact]
    public void TryParseStateChange_ReadsEntityStatesAndContext()
    {
        var change = HomeAssistantEvents.TryParseStateChange(StateChangedJson);

        Assert.NotNull(change);
        Assert.Equal("switch.floor_heat", change.EntityId);
        Assert.Equal("off", change.OldState!.State);
        Assert.Equal("on", change.NewState!.State);
        Assert.Equal("Floor heating", change.NewState.Attributes["friendly_name"].GetString());
        Assert.Equal(10, change.NewState.LastChanged.Hour);
        Assert.Equal("01JNEW", change.ContextId);
    }

    [Fact]
    public void TryParseStateChange_NewStateIsNull_WhenTheEntityWasRemoved()
    {
        const string json = """
            {"id":1,"type":"event","event":{"event_type":"state_changed","data":{
              "entity_id":"light.kitchen",
              "old_state":{"entity_id":"light.kitchen","state":"on","attributes":{},"last_changed":"2026-11-06T10:00:00+00:00"},
              "new_state":null},"context":{"id":"01JGONE"}}}
            """;

        var change = HomeAssistantEvents.TryParseStateChange(json);

        Assert.NotNull(change);
        Assert.Null(change.NewState);
        Assert.Equal("on", change.OldState!.State);
    }

    [Fact]
    public void TryParseStateChange_OldStateIsNull_WhenTheEntityIsNew()
    {
        const string json = """
            {"id":1,"type":"event","event":{"event_type":"state_changed","data":{
              "entity_id":"light.kitchen",
              "old_state":null,
              "new_state":{"entity_id":"light.kitchen","state":"on","attributes":{},"last_changed":"2026-11-06T10:00:00+00:00"}},
              "context":{"id":"01JNEW"}}}
            """;

        var change = HomeAssistantEvents.TryParseStateChange(json);

        Assert.NotNull(change);
        Assert.Null(change.OldState);
        Assert.Equal("on", change.NewState!.State);
    }

    [Fact]
    public void TryParseStateChange_ReturnsNull_ForTheSubscriptionAnswer()
    {
        const string json = """{"id":1,"type":"result","success":true,"result":null}""";

        var change = HomeAssistantEvents.TryParseStateChange(json);

        Assert.Null(change);
    }

    [Fact]
    public void TryParseStateChange_ReturnsNull_ForOtherEventTypes()
    {
        const string json = """
            {"id":1,"type":"event","event":{"event_type":"call_service","data":{"domain":"switch"},"context":{"id":"x"}}}
            """;

        var change = HomeAssistantEvents.TryParseStateChange(json);

        Assert.Null(change);
    }

    [Fact]
    public void TryParseStateChange_Throws_WhenAStateChangeHasNoData()
    {
        const string json = """{"id":1,"type":"event","event":{"event_type":"state_changed"}}""";

        var error = Assert.Throws<InvalidOperationException>(() => HomeAssistantEvents.TryParseStateChange(json));

        Assert.Contains("no data", error.Message);
    }

    [Fact]
    public void TryParseStateChange_Throws_WhenMessageIsNotJson()
    {
        var error = Assert.Throws<InvalidOperationException>(() => HomeAssistantEvents.TryParseStateChange("{not json"));

        Assert.Contains("not JSON", error.Message);
    }

    // The shape Home Assistant sends for automation_triggered. The id is in item_id, the id of the automation's config.
    const string AutomationTriggeredJson = """
        {
          "id": 2,
          "type": "event",
          "event": {
            "event_type": "automation_triggered",
            "data": {
              "name": "Grubbling: Floor heat on at 06:30",
              "entity_id": "automation.grubbling_floor_heat_on_at_06_30",
              "item_id": "grubbling_abc12345",
              "run_id": "01JRUN"
            },
            "origin": "LOCAL",
            "time_fired": "2026-11-06T05:30:00.000000+00:00",
            "context": { "id": "01JRUN", "parent_id": null, "user_id": null }
          }
        }
        """;

    [Fact]
    public void TryParseAutomationFired_ReadsTheAutomationIdAndTheContext()
    {
        var fired = HomeAssistantEvents.TryParseAutomationFired(AutomationTriggeredJson);

        Assert.NotNull(fired);
        Assert.Equal("grubbling_abc12345", fired.AutomationId);
        Assert.Equal("automation.grubbling_floor_heat_on_at_06_30", fired.EntityId);
        Assert.Equal("01JRUN", fired.ContextId);
    }

    [Fact]
    public void TryParseAutomationFired_ReturnsNull_ForAnAutomationWithNoId()
    {
        var json = AutomationTriggeredJson.Replace("\"item_id\": \"grubbling_abc12345\",", string.Empty);

        Assert.Null(HomeAssistantEvents.TryParseAutomationFired(json));
    }

    [Fact]
    public void TryParseAutomationFired_ReturnsNull_ForTheSubscriptionAnswer()
    {
        const string answer = """{"id":2,"type":"result","success":true,"result":null}""";

        Assert.Null(HomeAssistantEvents.TryParseAutomationFired(answer));
    }

    [Fact]
    public void TryParseAutomationFired_ReturnsNull_ForAStateChange()
    {
        Assert.Null(HomeAssistantEvents.TryParseAutomationFired(StateChangedJson));
    }
}
