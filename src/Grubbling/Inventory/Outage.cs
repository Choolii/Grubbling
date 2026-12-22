namespace Grubbling.Inventory;

// Many entities that went unavailable together and have not come back. It is almost always an integration that did not
// start after a restart, so code reports it once instead of the AI raising one concern per device.
// Since is the start with its day, such as "05:11 today". Text is the warning the page shows. EntityIds are kept for the
// run, and the page does not get them.
public sealed record Outage(
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Total,
    List<IntegrationCount> Integrations,
    List<string> EntityIds,
    string Since,
    string Text);

public sealed record IntegrationCount(string Integration, int Count);
