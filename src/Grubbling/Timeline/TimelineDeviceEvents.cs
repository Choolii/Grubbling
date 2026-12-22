using Grubbling.Rules;
using Grubbling.Switches;

namespace Grubbling.Timeline;

// Each on and off of a watched device, with what turned it. A limit that turned a device off gets its own title and is
// good, because the limit did its job. Pure: the caller passes in the switches, the instructions and the names.
public static class TimelineDeviceEvents
{
    public static List<TimelineEvent> From(IEnumerable<DeviceSwitch> switches, List<Instruction> instructions, Dictionary<string, string?> names)
    {
        var byId = instructions.ToDictionary(instruction => instruction.Id);
        return switches.Select(item => Of(item, byId, names)).ToList();
    }

    static TimelineEvent Of(DeviceSwitch item, Dictionary<string, Instruction> byId, Dictionary<string, string?> names)
    {
        var name = TimelineWords.NameOf(item.EntityId, names) ?? "A device";
        if (item.State == SwitchReading.On)
        {
            return Event(item, $"{name} turned on", $"Turned on by {CauseText(item.Cause)}.", TimelineTints.Info);
        }

        if (LimitOf(item.Cause, byId) is { } limit)
        {
            return LimitEvent(item, name, limit.Instruction, limit.Minutes);
        }

        return Event(item, $"{name} turned off", OffWhy(item), TimelineTints.Info);
    }

    // "Limit: turned off Garage plug after 2 h", with the rule's own words and how long the device was on.
    static TimelineEvent LimitEvent(DeviceSwitch item, string name, Instruction limit, int minutes)
    {
        var title = $"Limit: turned off {name} after {LimitText(minutes)}";
        var summary = limit.Summary ?? limit.Text;
        var why = item.MinutesOn is { } onFor ? $"{summary} Was on {Duration(onFor)}." : summary;
        return Event(item, title, why, TimelineTints.Good);
    }

    static string OffWhy(DeviceSwitch item)
    {
        var cause = $"Turned off by {CauseText(item.Cause)}.";
        return item.MinutesOn is { } onFor ? $"{cause} Was on {Duration(onFor)}." : cause;
    }

    // The limit that switched the device off, with its time in minutes. Null when another cause did, or the rule is not a limit.
    static (Instruction Instruction, int Minutes)? LimitOf(SwitchCause cause, Dictionary<string, Instruction> byId)
    {
        if (cause.InstructionId is null || !byId.TryGetValue(cause.InstructionId, out var instruction))
        {
            return null;
        }

        return RuleLimit.Of(instruction.Rule) is { } limit ? (instruction, limit.Minutes) : null;
    }

    // The cause as a phrase, such as "automation Morning coffee" or "Grubbling rule: Garage plug at most 2 h".
    // A name that ends in a full stop loses it, because the sentence adds its own.
    static string CauseText(SwitchCause cause)
    {
        var name = cause.Name?.TrimEnd('.');
        return cause.Kind switch
        {
            SwitchCauseKinds.Automation when cause.InstructionId is not null => $"Grubbling rule: {name}",
            SwitchCauseKinds.Automation when string.IsNullOrWhiteSpace(name) => "an automation",
            SwitchCauseKinds.Automation => $"automation {name}",
            SwitchCauseKinds.Grubbling => "Grubbling",
            SwitchCauseKinds.Person => "someone in Home Assistant",
            _ => "the device itself or something outside Home Assistant"
        };
    }

    // "2 h 0 min", or "45 min": how long a device was on.
    static string Duration(int minutes)
    {
        var hours = minutes / 60;
        var rest = minutes % 60;
        return hours == 0 ? $"{rest} min" : $"{hours} h {rest} min";
    }

    // "2 h" for a whole number of hours, the way a limit is named, and "1 h 30 min" otherwise.
    static string LimitText(int minutes)
    {
        var wholeHours = minutes >= 60 && minutes % 60 == 0;
        return wholeHours ? $"{minutes / 60} h" : Duration(minutes);
    }

    static TimelineEvent Event(DeviceSwitch item, string title, string why, string tint)
    {
        return new TimelineEvent
        {
            TimeUtc = item.TimeUtc,
            Type = TimelineTypes.Device,
            Title = title,
            Why = why,
            EntityId = item.EntityId,
            InstructionId = item.Cause.InstructionId,
            Tint = tint
        };
    }
}
