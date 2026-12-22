using Grubbling.HomeModel;

namespace Grubbling.Rules;

// Every check that names a device goes through here, so each one reports a missing or protected device the same way.
public static class EntityChecks
{
    // Flattens the rooms and the unassigned list, so one lookup finds any device by its entity id.
    public static Dictionary<string, HomeDevice> IndexDevices(HomeSnapshot home)
    {
        var devices = new Dictionary<string, HomeDevice>();

        foreach (var room in home.Rooms)
        {
            AddAll(devices, room.Devices);
        }

        AddAll(devices, home.Unassigned);
        return devices;
    }

    // The last words of the problem for a device that is not in the home. The problem is saved with its instruction,
    // so IsNotADevice is how a later read finds it again.
    const string NotADeviceEnding = "is not a device in your home.";

    public static bool IsNotADevice(string problem)
    {
        return problem.EndsWith(NotADeviceEnding, StringComparison.Ordinal);
    }

    // Returns the device, or null after adding a problem. A null result means the caller skips its own checks.
    // neededBy names the check's owner, such as "The state trigger", so a blank id says where it is.
    public static HomeDevice? FindDevice(string? entityId, string neededBy, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        if (string.IsNullOrWhiteSpace(entityId))
        {
            findings.AddProblem($"{neededBy} needs an entityId.");
            return null;
        }

        if (devices.TryGetValue(entityId, out var device))
        {
            return device;
        }

        findings.AddProblem($"{entityId} {NotADeviceEnding}");
        return null;
    }

    // A protected device is never changed or planned, even when the user asks. The message says what was refused.
    public static void CheckNotProtected(HomeDevice device, string refusedAction, Findings findings)
    {
        if (!device.IsProtected)
        {
            return;
        }

        findings.AddProblem($"{device.EntityId} is protected, so Grubbling will not {refusedAction}.");
    }

    static void AddAll(Dictionary<string, HomeDevice> devices, List<HomeDevice> list)
    {
        foreach (var device in list)
        {
            devices[device.EntityId] = device;
        }
    }
}
