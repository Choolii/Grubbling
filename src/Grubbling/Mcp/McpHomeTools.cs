using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using Grubbling.HomeModel;

namespace Grubbling.Mcp;

// The Home page as MCP tools: the home, its memory notes, its devices and what is set up. Each tool calls the page's own API
// (see McpApi), so it reads and checks exactly what the page does. A tool that changes something runs through McpChanges:
// only a client with the right may, and it is written on the timeline. The answer is the page's JSON as it is.
[McpServerToolType]
public sealed class McpHomeTools
{
    // Reads
    [McpServerTool(Name = "get_home", ReadOnly = true)]
    [Description("Returns the home as the Home page shows it: rooms, devices with their profile and state, unassigned devices, notes and the price sensor.")]
    public static Task<string> GetHomeAsync(McpApi api, CancellationToken cancellationToken = default)
    {
        return api.GetAsync("api/home", cancellationToken);
    }

    [McpServerTool(Name = "get_home_description", ReadOnly = true)]
    [Description("Returns the home as a plain text description, the same text the AI reads about the home.")]
    public static Task<string> GetHomeDescriptionAsync(McpApi api, CancellationToken cancellationToken = default)
    {
        return api.GetAsync("api/home/description", cancellationToken);
    }

    [McpServerTool(Name = "get_home_notes", ReadOnly = true)]
    [Description("Returns the home's memory notes, the ones the AI reads. Each has an id, its text and the device it is about, if any.")]
    public static Task<string> GetHomeNotesAsync(McpApi api, CancellationToken cancellationToken = default)
    {
        return api.GetAsync("api/home/notes", cancellationToken);
    }

    [McpServerTool(Name = "get_status", ReadOnly = true)]
    [Description("Returns what is set up and what is missing: the AI, the price sensor and its recipe, the time zone, dry run, the current price notice and the add-on version.")]
    public static Task<string> GetStatusAsync(McpApi api, CancellationToken cancellationToken = default)
    {
        return api.GetAsync("api/status", cancellationToken);
    }

    // Changes: the day plan

    [McpServerTool(Name = "remake_day_plan", ReadOnly = false)]
    [Description("Makes the day plan again now, the same as Plan again now on the Home tab. Needs the client's right to change Grubbling.")]
    public static Task<string> RemakeDayPlanAsync(McpApi api, McpChanges changes, CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Made the day plan again",
            () => api.PostAsync("api/day-plan/remake", null, cancellationToken),
            cancellationToken);
    }

    // Changes: home notes and devices

    [McpServerTool(Name = "add_home_note", ReadOnly = false)]
    [Description("Adds a short memory note the AI reads, the same as adding a note on the Home page. Notes are at most 500 characters. Needs the client's right to change Grubbling.")]
    public static Task<string> AddHomeNoteAsync(
        McpApi api,
        McpChanges changes,
        [Description("The note text, in plain words, at most 500 characters.")] string text,
        [Description("The entity id the note is about, such as switch.water_heater. Left out makes it a note about the home in general.")] string? entity_id = null,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Added a home note",
            () => api.PostAsync("api/home/notes", new { text, entityId = entity_id }, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "delete_home_note", ReadOnly = false, Destructive = true)]
    [Description("Deletes a memory note, the same as Delete on the Home page. It cannot be undone. Needs the client's right to change Grubbling.")]
    public static Task<string> DeleteHomeNoteAsync(
        McpApi api,
        McpChanges changes,
        [Description("The note id, from get_home_notes.")] string id,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Deleted home note {id}",
            () => api.DeleteAsync($"api/home/notes/{Uri.EscapeDataString(id)}", cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "set_device_settings", ReadOnly = false)]
    [Description("Saves a device's settings: its nicknames, room, whether it can be shifted in time, its power draw, its energy sensor, Protected, whether agents may act on it, and its notes. Fields left out keep the value the device has now. Needs the client's right to change Grubbling.")]
    public static Task<string> SetDeviceSettingsAsync(
        McpApi api,
        McpChanges changes,
        [Description("The device's entity id, from get_home.")] string entity_id,
        [Description("Other names the user calls the device by, such as \"the car\". Left out keeps the current names.")] List<string>? nicknames = null,
        [Description("The room the device is in. Wins over the area Home Assistant has. Left out keeps the current room.")] string? room = null,
        [Description("True when the load can be moved in time, such as a water heater. Left out keeps the current value.")] bool? can_shift = null,
        [Description("Typical draw while running in kW, as the user states it. Must be above zero. Left out keeps the current value.")] decimal? power_kw = null,
        [Description("A sensor counting the device's energy in kWh, for the Economy tab. An empty string clears it. Left out keeps the current value.")] string? energy_sensor_id = null,
        [Description("True to protect the device, false to un-protect it. Left out keeps the current value.")] bool? is_protected = null,
        [Description("True when agents may switch the device without asking. Not allowed on a protected device. Left out keeps the current value.")] bool? agents_may_act = null,
        [Description("A note about the device, in plain words. Left out keeps the current note.")] string? notes = null,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Changed the settings of {entity_id}",
            () => SaveDeviceSettingsAsync(api, entity_id, nicknames, room, can_shift, power_kw, energy_sensor_id, is_protected, agents_may_act, notes, cancellationToken),
            cancellationToken);
    }

    // The page replaces the whole profile, so the change starts from the profile the device has now.
    static async Task<string> SaveDeviceSettingsAsync(
        McpApi api,
        string entityId,
        List<string>? nicknames,
        string? room,
        bool? canShift,
        decimal? powerKw,
        string? energySensorId,
        bool? isProtected,
        bool? agentsMayAct,
        string? notes,
        CancellationToken ct)
    {
        var home = await api.GetAsync("api/home", ct);
        if (McpApi.IsError(home))
        {
            return home;
        }

        var profile = CurrentProfile(home, entityId);
        if (profile is null)
        {
            // Saving from nothing would wipe what the device has, so a device the page does not show is not changed.
            return JsonSerializer.Serialize(new { mcpError = 404, answer = new { error = $"{entityId} is not on the Home page, so its settings cannot be read first. Nothing was changed." } });
        }

        profile.EntityId = entityId;

        if (nicknames is not null)
        {
            profile.Nicknames = nicknames;
        }

        if (room is not null)
        {
            profile.Room = room;
        }

        if (canShift is not null)
        {
            profile.CanShift = canShift.Value;
        }

        if (powerKw is not null)
        {
            profile.PowerKw = powerKw;
        }

        // An empty sensor id is saved as blank, which DeviceSaver turns into "no sensor".
        if (energySensorId is not null)
        {
            profile.EnergySensorId = energySensorId;
        }

        if (isProtected is not null)
        {
            profile.IsProtected = isProtected;
        }

        if (agentsMayAct is not null)
        {
            profile.AgentsMayAct = agentsMayAct.Value;
        }

        if (notes is not null)
        {
            profile.Notes = notes;
        }

        return await api.PutAsync($"api/home/devices/{Uri.EscapeDataString(entityId)}", profile, ct);
    }

    // The device's profile as the home answer has it. A device with no profile yet starts from the defaults.
    // Null when the home answer does not list the device.
    static DeviceProfile? CurrentProfile(string home, string entityId)
    {
        using var document = JsonDocument.Parse(home);
        foreach (var device in AllDevices(document.RootElement))
        {
            if (device.TryGetProperty("entityId", out var id) && id.GetString() == entityId)
            {
                return ProfileOf(device);
            }
        }

        return null;
    }

    static DeviceProfile ProfileOf(JsonElement device)
    {
        if (device.TryGetProperty("profile", out var profile) && profile.ValueKind == JsonValueKind.Object)
        {
            return profile.Deserialize<DeviceProfile>(JsonSerializerOptions.Web) ?? new DeviceProfile();
        }

        return new DeviceProfile();
    }

    // The devices in the rooms, then the ones with no room.
    static IEnumerable<JsonElement> AllDevices(JsonElement home)
    {
        foreach (var room in ItemsOf(home, "rooms"))
        {
            foreach (var device in ItemsOf(room, "devices"))
            {
                yield return device;
            }
        }

        foreach (var device in ItemsOf(home, "unassigned"))
        {
            yield return device;
        }
    }

    static IEnumerable<JsonElement> ItemsOf(JsonElement element, string name)
    {
        if (element.TryGetProperty(name, out var items) && items.ValueKind == JsonValueKind.Array)
        {
            return items.EnumerateArray();
        }

        return [];
    }
}
