using Grubbling.Rules;
using Grubbling.Switches;
using Grubbling.Timeline;
using Xunit;

namespace Grubbling.Tests.Timeline;

// Device events on the timeline: what turned a watched device on or off, and a limit that did its job.
public sealed class TimelineDeviceEventsTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
    static readonly DateOnly Friday = new(2026, 11, 6);
    const string Plug = "switch.garage_plug";

    [Fact]
    public void AnOn_ByAnAutomation_NamesTheAutomation()
    {
        var item = Build(Switch("on", LocalAt(6, 7), new SwitchCause(SwitchCauseKinds.Automation, "Morning coffee", null)));

        Assert.Equal("Garage plug turned on", item.Title);
        Assert.Equal("Turned on by automation Morning coffee.", item.Why);
        Assert.Equal(TimelineTypes.Device, item.Type);
        Assert.Equal(TimelineTints.Info, item.Tint);
    }

    [Fact]
    public void AnOn_ByAGrubblingRule_WhoseNameEndsInAFullStop_EndsInOneFullStop()
    {
        var item = Build(Switch("on", LocalAt(6, 7), new SwitchCause(SwitchCauseKinds.Automation, "Turn on below 14 °C.", "rule0001")));

        Assert.Equal("Turned on by Grubbling rule: Turn on below 14 °C.", item.Why);
    }

    [Fact]
    public void AnOff_ByAGrubblingRule_NamesTheRuleAndHowLongItWasOn()
    {
        var item = Build(
            Switch("off", LocalAt(6, 9), new SwitchCause(SwitchCauseKinds.Automation, "Garage plug at most 2 h", "rule0001"), minutesOn: 120),
            instructions: [SavedRule("rule0001", "Garage plug at most 2 h", LimitRule(minutes: null))]);

        Assert.Equal("Garage plug turned off", item.Title);
        Assert.Equal("Turned off by Grubbling rule: Garage plug at most 2 h. Was on 2 h 0 min.", item.Why);
        Assert.Equal(TimelineTints.Info, item.Tint);
    }

    [Fact]
    public void AnOff_ByALimit_SaysItStoppedItAfterTheLimit_AndIsGood()
    {
        var item = Build(
            Switch("off", LocalAt(6, 9), new SwitchCause(SwitchCauseKinds.Automation, "Garage plug at most 2 h", "limit001"), minutesOn: 120),
            instructions: [SavedRule("limit001", "Garage plug at most 2 h.", LimitRule(minutes: 120))]);

        Assert.Equal("Limit: turned off Garage plug after 2 h", item.Title);
        Assert.Equal("Garage plug at most 2 h. Was on 2 h 0 min.", item.Why);
        Assert.Equal(TimelineTints.Good, item.Tint);
        Assert.Equal("limit001", item.InstructionId);
    }

    [Fact]
    public void ALimitOfNinetyMinutes_IsNamedInHoursAndMinutes()
    {
        var item = Build(
            Switch("off", LocalAt(6, 9), new SwitchCause(SwitchCauseKinds.Automation, "Garage plug at most 90 min", "limit001"), minutesOn: 90),
            instructions: [SavedRule("limit001", "Garage plug at most 90 min.", LimitRule(minutes: 90))]);

        Assert.Equal("Limit: turned off Garage plug after 1 h 30 min", item.Title);
    }

    [Fact]
    public void AnOn_ByAPerson_SaysSomeoneInHomeAssistant()
    {
        var item = Build(Switch("on", LocalAt(6, 7), new SwitchCause(SwitchCauseKinds.Person, null, null)));

        Assert.Equal("Turned on by someone in Home Assistant.", item.Why);
    }

    [Fact]
    public void AnOn_ByTheDevice_SaysTheDeviceItself()
    {
        var item = Build(Switch("on", LocalAt(6, 7), new SwitchCause(SwitchCauseKinds.Device, null, null)));

        Assert.Equal("Turned on by the device itself or something outside Home Assistant.", item.Why);
    }

    [Fact]
    public void AnOn_ByGrubbling_SaysGrubbling()
    {
        var item = Build(Switch("on", LocalAt(6, 7), new SwitchCause(SwitchCauseKinds.Grubbling, null, null)));

        Assert.Equal("Turned on by Grubbling.", item.Why);
    }

    [Fact]
    public void ADeviceEvent_IsPlacedOnTheDayItHappened()
    {
        var sources = Sources([Switch("on", LocalAt(5, 23, 30), new SwitchCause(SwitchCauseKinds.Person, null, null))]);

        Assert.Empty(TimelineBuilder.Build(Friday, Zone, sources));
    }

    static TimelineEvent Build(DeviceSwitch item, List<Instruction>? instructions = null)
    {
        return Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources([item], instructions)));
    }

    static TimelineSources Sources(List<DeviceSwitch> switches, List<Instruction>? instructions = null)
    {
        var names = new Dictionary<string, string?> { [Plug] = "Garage plug" };
        return new TimelineSources([], [], [], switches, instructions ?? [], null, names, [], []);
    }

    static DeviceSwitch Switch(string state, DateTimeOffset time, SwitchCause cause, int? minutesOn = null)
    {
        return new DeviceSwitch { TimeUtc = time, EntityId = Plug, State = state, Cause = cause, MinutesOn = minutesOn };
    }

    static Instruction SavedRule(string id, string summary, Rule rule)
    {
        return new Instruction { Id = id, Summary = summary, Status = InstructionStatus.Active, Rule = rule };
    }

    static Rule LimitRule(int? minutes)
    {
        return new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = Plug, To = "on", ForMinutes = minutes },
            Actions = [new RuleAction { Service = "switch.turn_off", EntityId = Plug }]
        };
    }

    // Local time in November 2026, in the home's zone. Stockholm is one hour ahead of UTC then.
    static DateTimeOffset LocalAt(int day, int hour, int minute = 0)
    {
        return new DateTimeOffset(2026, 11, day, hour, minute, 0, TimeSpan.FromHours(1));
    }
}
