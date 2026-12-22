using Grubbling.HomeModel;

namespace Grubbling.Rules;

// Checks each action: the service name, the entity it runs on, and whether Grubbling may call that service.
public static class ActionChecks
{
    const string NotifyDomain = "notify";

    // Home Assistant merges "data" into the service call's target. A key such as entity_id would then pick a
    // different device, and would get past the protected and entity checks. So these keys are refused.
    static readonly HashSet<string> TargetKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "entity_id", "device_id", "area_id", "floor_id", "label_id"
    };

    // The services Grubbling may call, by domain. Anything else is refused, so the user is never surprised.
    // notify is not in this table, because any notify service name is fine.
    // toggle is left out on purpose: a retried toggle can flip the device twice, so turn_on and turn_off are used instead.
    static readonly Dictionary<string, HashSet<string>> AllowedServices = new()
    {
        ["switch"] = ["turn_on", "turn_off"],
        ["light"] = ["turn_on", "turn_off"],
        ["fan"] = ["turn_on", "turn_off"],
        ["input_boolean"] = ["turn_on", "turn_off"],
        ["climate"] = ["set_temperature", "set_hvac_mode", "turn_on", "turn_off"],
        ["water_heater"] = ["set_temperature", "set_operation_mode", "turn_on", "turn_off"],
        ["cover"] = ["open_cover", "close_cover"],

        // Only temperature numbers reach the home, such as a heat pump's offset (see HomeOverview).
        ["number"] = ["set_value"]
    };

    public static void CheckAll(List<RuleAction> actions, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        foreach (var action in actions)
        {
            // The drafted JSON can hold null entries. They are reported, never dereferenced.
            if (action is null)
            {
                findings.AddProblem("An empty action entry was found.");
                continue;
            }

            CheckAction(action, devices, findings);
        }
    }

    static void CheckAction(RuleAction action, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        CheckTargetKeys(action, findings);

        if (!TryParseService(action.Service, out var domain, out var service))
        {
            findings.AddProblem($"'{action.Service}' is not a service name. Write it as domain.service, such as switch.turn_on.");
            return;
        }

        if (domain == NotifyDomain)
        {
            CheckNotify(action, findings);
            return;
        }

        CheckDeviceService(action, domain, service, devices, findings);
    }

    static void CheckTargetKeys(RuleAction action, Findings findings)
    {
        if (action.Data is null)
        {
            return;
        }

        foreach (var key in action.Data.Keys)
        {
            if (TargetKeys.Contains(key))
            {
                findings.AddProblem($"'{key}' is not allowed in data. Name the device in entityId instead.");
            }
        }
    }

    // Notifications go to the user's phone, not to a device, so an entity would be wrong here.
    static void CheckNotify(RuleAction action, Findings findings)
    {
        if (!string.IsNullOrWhiteSpace(action.EntityId))
        {
            findings.AddProblem("notify actions must not name an entity.");
        }
    }

    static void CheckDeviceService(
        RuleAction action,
        string domain,
        string service,
        Dictionary<string, HomeDevice> devices,
        Findings findings)
    {
        var device = EntityChecks.FindDevice(action.EntityId, $"The action {action.Service}", devices, findings);
        if (device is null)
        {
            return;
        }

        if (device.Domain != domain)
        {
            findings.AddProblem($"{action.Service} cannot run on {device.EntityId}. Use a {device.Domain} service for it.");
        }

        if (!IsAllowed(domain, service))
        {
            findings.AddProblem($"{action.Service} is not an allowed service for {device.EntityId}.");
        }

        EntityChecks.CheckNotProtected(device, "change it", findings);
    }

    // The executor refuses the same keys again at run time, so both places share one list.
    public static bool IsTargetKey(string key)
    {
        return TargetKeys.Contains(key);
    }

    static bool IsAllowed(string domain, string service)
    {
        return AllowedServices.TryGetValue(domain, out var services) && services.Contains(service);
    }

    // "switch.turn_on" becomes ("switch", "turn_on"). Anything without exactly one dot is not a service name.
    static bool TryParseService(string? service, out string domain, out string name)
    {
        domain = string.Empty;
        name = string.Empty;

        if (string.IsNullOrWhiteSpace(service))
        {
            return false;
        }

        var parts = service.Split('.');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
        {
            return false;
        }

        domain = parts[0];
        name = parts[1];
        return true;
    }
}
