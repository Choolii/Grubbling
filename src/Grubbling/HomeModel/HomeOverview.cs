using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.Prices;

namespace Grubbling.HomeModel;

// Builds the home from Home Assistant plus what Grubbling stores.
public sealed class HomeOverview(
    HomeAssistantClient homeAssistant,
    HomeStore store,
    ILogger<HomeOverview> logger)
{
    // Domains that matter for planning or safety. Scripts, automations, the sun and so on are noise here.
    // binary_sensor is not in this list. It is filtered by device class below.
    static readonly HashSet<string> RelevantDomains =
    [
        "switch", "light", "climate", "water_heater", "input_boolean", "fan",
        "cover", "lock", "alarm_control_panel"
    ];

    // Sensors are only useful when they measure something the planner needs.
    static readonly HashSet<string> RelevantSensorClasses = ["power", "energy", "temperature", "monetary"];

    // A real home has dozens of connectivity and update sensors. Listing them all would bloat the prompt,
    // so only binary sensors that describe the state of the home are kept.
    static readonly HashSet<string> RelevantBinarySensorClasses =
    [
        "door", "window", "opening", "garage_door", "occupancy", "presence", "plug", "power", "running"
    ];

    // A number in degrees is a setting the planner can change, such as a heat pump's offset. Other numbers are
    // configuration noise, so they stay off the device list. Only Celsius, because every setting is shown and checked in °C.
    const string CelsiusUnit = "°C";

    // Locks, alarms and covers (garage doors) are protected unless the user says otherwise. Moving them by mistake is costly.
    static readonly HashSet<string> ProtectedByDefaultDomains = ["lock", "alarm_control_panel", "cover"];

    // Nordpool integrations publish today's prices in this attribute, so a sensor with it is kept on the device list.
    const string RawTodayAttribute = "raw_today";

    // Currency codes that show up in a price sensor's unit, such as "SEK/kWh" or "EUR".
    static readonly string[] CurrencyCodes = ["SEK", "NOK", "DKK", "EUR", "PLN", "GBP", "USD", "CHF"];

    public async Task<HomeSnapshot> BuildAsync(CancellationToken ct = default)
    {
        var states = await homeAssistant.GetStatesAsync(ct);
        var areas = await LoadAreasAsync(ct);
        var home = await store.LoadAsync(ct);

        var devices = states
            .Where(IsRelevant)
            .Select(state => ToDevice(state, home, areas))
            .OrderBy(device => device.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var priceSensor = home.PriceSensorEntityId;
        var candidates = PriceSensorCandidates(states);
        return new HomeSnapshot
        {
            Rooms = GroupIntoRooms(devices),
            Unassigned = devices.Where(device => device.Room is null).ToList(),
            Notes = home.Notes,
            Handbooks = home.Handbooks,
            PriceSensorEntityId = priceSensor,
            PriceSensorCandidates = candidates,
            SuggestedPriceSensorEntityId = priceSensor is null ? candidates.FirstOrDefault() : null,
            AllowOnlineLookup = home.AllowOnlineLookup,
            PriceForecastZone = home.PriceForecast?.Zone,
            PriceForecastName = home.PriceForecast?.Name,
            PriceForecastZones = PriceForecastSource.SpotNordZones,
            Energy = home.Energy
        };
    }

    public static bool IsRelevant(EntityState entity)
    {
        if (RelevantDomains.Contains(entity.Domain))
        {
            return true;
        }

        if (entity.Domain == "binary_sensor")
        {
            return HasDeviceClass(entity, RelevantBinarySensorClasses);
        }

        if (entity.Domain == "sensor")
        {
            return HasDeviceClass(entity, RelevantSensorClasses) || entity.Attributes.ContainsKey(RawTodayAttribute);
        }

        if (entity.Domain == "number")
        {
            return IsTemperatureNumber(entity);
        }

        return false;
    }

    static bool IsTemperatureNumber(EntityState entity)
    {
        return ReadText(entity, "unit_of_measurement") == CelsiusUnit;
    }

    // The user's room wins over the Home Assistant area. Blank counts as not set.
    public static string? ResolveRoom(DeviceProfile? profile, string? haArea)
    {
        var profileRoom = profile?.Room;
        if (!string.IsNullOrWhiteSpace(profileRoom))
        {
            return profileRoom;
        }

        if (!string.IsNullOrWhiteSpace(haArea))
        {
            return haArea;
        }

        return null;
    }

    // The user's answer wins. Without one, the domain decides.
    public static bool ResolveProtected(DeviceProfile? profile, string domain)
    {
        return profile?.IsProtected ?? IsProtectedByDefault(domain);
    }

    static bool IsProtectedByDefault(string domain)
    {
        return ProtectedByDefaultDomains.Contains(domain);
    }

    // Areas only add a room name. The device list matters more, so when areas cannot be read we carry on without them.
    async Task<Dictionary<string, string>> LoadAreasAsync(CancellationToken ct)
    {
        try
        {
            return await homeAssistant.GetEntityAreasAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The caller went away. That is not an area failure, so do not hide it.
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read areas from Home Assistant. Devices without a room in the profile will show no room.");
            return new Dictionary<string, string>();
        }
    }

    static bool HasDeviceClass(EntityState entity, HashSet<string> allowedClasses)
    {
        var deviceClass = ReadText(entity, "device_class");
        if (deviceClass is null)
        {
            return false;
        }

        return allowedClasses.Contains(deviceClass);
    }

    static HomeDevice ToDevice(EntityState state, HomeData home, Dictionary<string, string> areas)
    {
        var profile = home.Devices.FirstOrDefault(device => device.EntityId == state.EntityId);
        areas.TryGetValue(state.EntityId, out var area);

        return new HomeDevice
        {
            EntityId = state.EntityId,
            Name = ResolveName(state),
            Domain = state.Domain,
            State = state.State,
            Unit = ReadText(state, "unit_of_measurement"),
            Room = ResolveRoom(profile, area),
            Profile = profile,
            IsProtected = ResolveProtected(profile, state.Domain),
            TargetTemperature = SettingReadings.SettingOf(state),
            CurrentTemperature = ReadNumber(state, "current_temperature"),
            MinTemperature = SettingReadings.LowestOf(state),
            MaxTemperature = SettingReadings.HighestOf(state),
            DeviceClass = ReadText(state, "device_class"),
            LastSeenUtc = state.LastSeen
        };
    }

    internal static string ResolveName(EntityState state)
    {
        var friendlyName = ReadText(state, "friendly_name");
        if (string.IsNullOrWhiteSpace(friendlyName))
        {
            return state.EntityId;
        }

        return friendlyName;
    }

    // devices must already be sorted by name, so every room's list comes out sorted too.
    static List<HomeRoom> GroupIntoRooms(List<HomeDevice> devices)
    {
        var byRoom = new SortedDictionary<string, List<HomeDevice>>(StringComparer.OrdinalIgnoreCase);

        foreach (var device in devices)
        {
            if (device.Room is null)
            {
                continue;
            }

            if (!byRoom.ContainsKey(device.Room))
            {
                byRoom[device.Room] = [];
            }

            byRoom[device.Room].Add(device);
        }

        return byRoom
            .Select(pair => new HomeRoom { Name = pair.Key, Devices = pair.Value })
            .ToList();
    }

    // Sensors with a price unit come first, sorted by entity id. Sensors that only hold a list, such as a weather forecast,
    // come after them, so they do not crowd the choice. The first entry is the suggestion.
    static List<string> PriceSensorCandidates(List<EntityState> states)
    {
        return states
            .Where(LooksLikePrices)
            .OrderBy(state => HasPriceUnit(state) ? 0 : 1)
            .ThenBy(state => state.EntityId, StringComparer.Ordinal)
            .Select(state => state.EntityId)
            .ToList();
    }

    // Generic on purpose: no integration is named. A sensor with a price unit, a currency, or a list counts. The user picks
    // the right one, and the learner works out the rest.
    static bool LooksLikePrices(EntityState state)
    {
        if (state.Domain != "sensor")
        {
            return false;
        }

        return HasPriceUnit(state) || state.Attributes.Values.Any(value => value.ValueKind == JsonValueKind.Array);
    }

    static bool HasPriceUnit(EntityState state)
    {
        var unit = ReadText(state, "unit_of_measurement") ?? string.Empty;
        if (unit.Contains("/kWh", StringComparison.OrdinalIgnoreCase) || unit.Contains("/MWh", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return CurrencyCodes.Any(code => unit.Contains(code, StringComparison.OrdinalIgnoreCase));
    }

    // Attributes are raw JSON. Read a value only when it really is text.
    internal static string? ReadText(EntityState entity, string key)
    {
        if (!entity.Attributes.TryGetValue(key, out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }

    // The same rule for numbers, such as a target temperature. A text value is not read as a number.
    internal static decimal? ReadNumber(EntityState entity, string key)
    {
        if (!entity.Attributes.TryGetValue(key, out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        return value.TryGetDecimal(out var number) ? number : null;
    }
}
