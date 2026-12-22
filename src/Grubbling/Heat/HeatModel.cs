namespace Grubbling.Heat;

// What an agent learned about how one building holds its heat, in a few plain sentences with numbers, such as "loses about
// 0.3 °C an hour at 0 °C outside". A home can have several buildings, such as a house and a guest cabin, each with its own
// model. The day plan reads them. Only the newest model of each building is kept.
public sealed record HeatModel
{
    public const int MaxLength = 1200;

    public const int MaxBuildingLength = 40;

    // The building's name as the agent wrote it, such as "House". Names are matched without regard to case.
    public string Building { get; init; } = string.Empty;

    public string Text { get; init; } = string.Empty;

    // The agent that wrote it, by name, so the user can see where it came from.
    public string AgentName { get; init; } = string.Empty;

    public DateTimeOffset WrittenUtc { get; init; }
}
