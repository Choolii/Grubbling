namespace Grubbling.HomeModel;

// Checks a device profile that came from the UI, before it is saved.
public static class DeviceProfileRules
{
    // Returns the first problem, or null when the profile is fine.
    public static string? FindProblem(DeviceProfile profile)
    {
        // A draw of zero or less would make the planner think the device costs nothing to run.
        if (profile.PowerKw is decimal powerKw && powerKw <= 0)
        {
            return "PowerKw must be above zero. Leave it out when the draw is unknown.";
        }

        if (!string.IsNullOrWhiteSpace(profile.EnergySensorId) && !profile.EnergySensorId.Trim().StartsWith("sensor.", StringComparison.Ordinal))
        {
            return "The energy sensor must be a sensor, such as sensor.heat_pump_energy. Leave it out when there is none.";
        }

        // Checked against the protection the device really has, so a cover or a lock that is protected by default is caught too.
        if (profile.AgentsMayAct && HomeOverview.ResolveProtected(profile, DomainOf(profile.EntityId)))
        {
            return "Agents cannot control a protected device. Untick the agents' right, or turn Protected off first.";
        }

        return null;
    }

    // "switch.floor_heat" becomes "switch". An empty entity id has no domain, which no default protection matches.
    static string DomainOf(string entityId)
    {
        return entityId.Split('.')[0];
    }

    // Trims nicknames and drops the blank ones. A null list means no nicknames.
    public static void TidyNicknames(DeviceProfile profile)
    {
        var tidy = new List<string>();

        // JSON can send a null list or a null entry, so both are checked here.
        foreach (var nickname in profile.Nicknames ?? [])
        {
            var trimmed = nickname?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            tidy.Add(trimmed);
        }

        profile.Nicknames = tidy;
    }
}
