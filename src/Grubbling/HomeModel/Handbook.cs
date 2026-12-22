namespace Grubbling.HomeModel;

// Things in the home that work together as one, and what to keep in mind about them. Such as a sauna cabin's heat pump,
// the thermometers that are its real thermostat, and the plug that shows whether it heats: "Turn it on with
// set_hvac_mode before setting the temperature". The user writes it, or approves the lines an agent suggests. The day
// plan, the drafter and the agents read it. It is not an instruction: it says how things are, not what the user wants.
public sealed class Handbook
{
    public const int MaxParts = 12;

    public const int MaxNotes = 15;

    public const int MaxNameLength = 60;

    public const int MaxNoteLength = 300;

    // Short, like a note's id, so the page can name it in a URL.
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    public string Name { get; set; } = string.Empty;

    public List<HandbookPart> Parts { get; set; } = [];

    public List<HandbookNote> Notes { get; set; } = [];

    public DateTimeOffset CreatedUtc { get; set; }
}

// One entity in a handbook, and what it does there (see HandbookRoles).
public sealed class HandbookPart
{
    public string EntityId { get; set; } = string.Empty;

    public string Role { get; set; } = HandbookRoles.Other;
}

// One thing to keep in mind. From is "you" for a line the user wrote, or the name of the agent that suggested it.
public sealed class HandbookNote
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    public string Text { get; set; } = string.Empty;

    public string From { get; set; } = HandbookNoteFrom.User;

    public DateTimeOffset AddedUtc { get; set; }
}

public static class HandbookNoteFrom
{
    public const string User = "you";
}

// What a part does. The words are the ones the page and the prompts show.
public static class HandbookRoles
{
    // The device Grubbling switches or sets.
    public const string Controls = "controls";

    // A sensor that shows how warm the place is, such as the thermometers that act as the real thermostat.
    public const string Measures = "measures";

    // A sensor that shows whether the device works, such as its plug's power.
    public const string ShowsEffect = "shows_effect";

    // Anything else that belongs, such as a door contact or a second heater.
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All = [Controls, Measures, ShowsEffect, Other];

    static readonly Dictionary<string, string> Words = new()
    {
        [Controls] = "controls",
        [Measures] = "measures the temperature",
        [ShowsEffect] = "shows whether it works",
        [Other] = "belongs to it"
    };

    public static string WordsOf(string role)
    {
        return Words.GetValueOrDefault(role, role);
    }
}
