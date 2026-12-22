using System.Globalization;
using System.Text;

namespace Grubbling.HomeModel;

// Plain text for the AI prompt. One line per device keeps it short and easy for the model to scan.
public static class HomeDescription
{
    public static string Describe(HomeSnapshot snapshot)
    {
        var text = new StringBuilder();

        AddLine(text, "Home layout. Devices marked PROTECTED must never be changed.");
        if (!HasDevices(snapshot))
        {
            AddLine(text, "No devices found.");
        }

        AppendRooms(text, snapshot.Rooms);
        AppendUnassigned(text, snapshot.Unassigned);
        AppendPriceSensor(text, snapshot.PriceSensorEntityId);
        AppendNotes(text, snapshot.Notes);
        AppendHandbooks(text, snapshot.Handbooks);

        return text.ToString();
    }

    // Things that work together as one, and what to keep in mind about them. The drafter reads them before it picks sensors.
    static void AppendHandbooks(StringBuilder text, List<Handbook> handbooks)
    {
        if (handbooks.Count == 0)
        {
            return;
        }

        AddLine(text, "Handbooks: things that work together as one, and what to keep in mind about them.");
        foreach (var handbook in handbooks)
        {
            foreach (var line in HandbookText.Lines(handbook))
            {
                AddLine(text, "- " + OneLine(line));
            }
        }
    }

    static bool HasDevices(HomeSnapshot snapshot)
    {
        return snapshot.Rooms.Count > 0 || snapshot.Unassigned.Count > 0;
    }

    static void AppendRooms(StringBuilder text, List<HomeRoom> rooms)
    {
        foreach (var room in rooms)
        {
            AddLine(text, $"Room: {OneLine(room.Name)}");
            AppendDevices(text, room.Devices);
        }
    }

    static void AppendUnassigned(StringBuilder text, List<HomeDevice> devices)
    {
        if (devices.Count == 0)
        {
            return;
        }

        AddLine(text, "Not in a room:");
        AppendDevices(text, devices);
    }

    static void AppendDevices(StringBuilder text, List<HomeDevice> devices)
    {
        foreach (var device in devices)
        {
            AddLine(text, DescribeDevice(device));
        }
    }

    static void AppendPriceSensor(StringBuilder text, string? entityId)
    {
        if (entityId is null)
        {
            return;
        }

        AddLine(text, $"Price sensor: {entityId}");
    }

    static void AppendNotes(StringBuilder text, List<MemoryNote> notes)
    {
        if (notes.Count == 0)
        {
            return;
        }

        AddLine(text, "Notes:");
        foreach (var note in notes)
        {
            AddLine(text, DescribeNote(note));
        }
    }

    // Example: - switch.floor_heat "Floor heating" (on) — can shift, 1.5 kW. Nicknames: floor heat. Note: ...
    static string DescribeDevice(HomeDevice device)
    {
        var value = device.Unit is null ? device.State : $"{device.State} {device.Unit}";
        var line = $"- {device.EntityId} \"{OneLine(device.Name)}\" ({value})";

        var facts = DeviceFacts(device);
        if (facts.Count > 0)
        {
            line += " — " + string.Join(", ", facts);
        }

        var nicknames = device.Profile?.Nicknames ?? [];
        if (nicknames.Count > 0)
        {
            line += ". Nicknames: " + string.Join(", ", nicknames.Select(OneLine));
        }

        var profileNotes = device.Profile?.Notes;
        if (!string.IsNullOrWhiteSpace(profileNotes))
        {
            line += ". Note: " + OneLine(profileNotes);
        }

        return line;
    }

    static List<string> DeviceFacts(HomeDevice device)
    {
        var facts = new List<string>();

        if (device.IsProtected)
        {
            facts.Add("PROTECTED, never change");
        }

        if (device.Profile?.CanShift == true)
        {
            facts.Add("can shift");
        }

        // Invariant culture keeps the dot in 1.5, so the prompt does not change with the machine's locale.
        if (device.Profile?.PowerKw is decimal powerKw)
        {
            facts.Add($"{powerKw.ToString(CultureInfo.InvariantCulture)} kW");
        }

        if (device.Domain is "climate" or "water_heater" or "number")
        {
            AddTemperatureFacts(facts, device);
        }

        return facts;
    }

    // The target, the current temperature and the range the device allows. An adjustment needs them to pick its limits, so
    // the AI can see them without asking. A fact the device does not report is left out.
    static void AddTemperatureFacts(List<string> facts, HomeDevice device)
    {
        if (device.TargetTemperature is decimal target)
        {
            facts.Add($"set to {Degrees(target)}");
        }

        if (device.CurrentTemperature is decimal current)
        {
            facts.Add($"now {Degrees(current)}");
        }

        if (device.MinTemperature is decimal lowest && device.MaxTemperature is decimal highest)
        {
            facts.Add($"allowed {Number(lowest)}–{Degrees(highest)}");
        }
    }

    static string Degrees(decimal value)
    {
        return Number(value) + " °C";
    }

    // Invariant culture, and no trailing ".0": 21 reads as 21, 21.5 as 21.5.
    static string Number(decimal value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    static string DescribeNote(MemoryNote note)
    {
        if (string.IsNullOrWhiteSpace(note.EntityId))
        {
            return $"- {OneLine(note.Text)}";
        }

        return $"- {OneLine(note.Text)} ({note.EntityId})";
    }

    // A line break inside a name or note would split one device into two lines, which confuses the model.
    static string OneLine(string value)
    {
        return value.ReplaceLineEndings(" ");
    }

    // Plain \n on every platform, so the text the AI sees does not depend on the OS.
    static void AddLine(StringBuilder text, string line)
    {
        text.Append(line).Append('\n');
    }
}
