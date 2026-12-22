namespace Grubbling.HomeAssistant;

// One automation_triggered event, which Home Assistant sends when an automation runs. Checked against Home Assistant's
// source (homeassistant/components/automation/entity.py): the event is sent after the automation's conditions passed, and
// when its actions start. So a run that failed its conditions is not reported. The event carries name, entity_id, item_id,
// run_id, and the context of the run. The automation's state has no "id" attribute, so the id comes from item_id, the
// id in the automation's config. EntityId is the automation's entity (automation.<name>), which automation.turn_off needs.
// ContextId is the context the actions of the run were started with. Name is the automation's name in Home Assistant.
public sealed record AutomationFired(string AutomationId, string EntityId, string ContextId, string Name = "")
{
    public const string PreviewEvent = "grubbling_rule_preview";

    public bool IsPreview { get; init; }

    public string? BlockedBy { get; init; }
}
