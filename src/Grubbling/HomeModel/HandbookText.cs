namespace Grubbling.HomeModel;

// A handbook as the prompts read it: its name, what each part does, and the lines to keep in mind. Plain lines, so the
// model reads them like the user's own notes.
public static class HandbookText
{
    // Such as "Sauna heat pump: climate.ac controls; sensor.sauna_temp measures the temperature."
    public static string PartsLine(Handbook handbook)
    {
        var parts = handbook.Parts.Select(part => $"{part.EntityId} {HandbookRoles.WordsOf(part.Role)}");
        return $"{handbook.Name}: {string.Join("; ", parts)}.";
    }

    public static List<string> Lines(Handbook handbook)
    {
        var lines = new List<string> { PartsLine(handbook) };
        lines.AddRange(handbook.Notes.Select(note => note.Text));
        return lines;
    }
}
