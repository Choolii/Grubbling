using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Switches;
using Xunit;

namespace Grubbling.Tests.Reviews;

// The runs of a day that stood out: far longer than the device usually ran, or longer than its limit allows.
public sealed class LongRunsTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
    static readonly DateOnly Friday = new(2026, 11, 6);
    const string Heater = "switch.floor_heat";

    [Fact]
    public void ARunTwiceTheUsualRun_StandsOut()
    {
        var switches = Earlier(minutes: 30, count: 3).Concat(Run(minutes: 61)).ToList();

        var found = LongRuns.On(Friday, Zone, switches, [], []);

        Assert.Equal(61, Assert.Single(found).Minutes);
    }

    [Fact]
    public void ARunExactlyTwiceTheUsualRun_DoesNotStandOut()
    {
        var switches = Earlier(minutes: 30, count: 3).Concat(Run(minutes: 60)).ToList();

        Assert.Empty(LongRuns.On(Friday, Zone, switches, [], []));
    }

    [Fact]
    public void WithFewerThanThreeEarlierRuns_TheUsualRunIsNotJudged()
    {
        var switches = Earlier(minutes: 30, count: 2).Concat(Run(minutes: 150)).ToList();

        Assert.Empty(LongRuns.On(Friday, Zone, switches, [], []));
    }

    [Fact]
    public void ARunLongerThanItsLimit_StandsOut_EvenWithNoUsualRun()
    {
        var switches = Run(minutes: 150).ToList();
        var limit = new Instruction
        {
            Rule = new Rule
            {
                Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = Heater, To = "on", ForMinutes = 120 },
                Actions = [new RuleAction { Service = "switch.turn_off", EntityId = Heater }]
            }
        };

        var found = LongRuns.On(Friday, Zone, switches, [limit], []);

        Assert.Equal(150, Assert.Single(found).Minutes);
    }

    [Fact]
    public void TheLongRun_KeepsItsCauseAndTheDeviceName()
    {
        var cause = new SwitchCause(SwitchCauseKinds.Automation, "Morning coffee", null);
        var switches = Earlier(minutes: 30, count: 3).Concat(Run(minutes: 150, cause)).ToList();
        var names = new Dictionary<string, string?> { [Heater] = "Floor heating" };

        var longRun = Assert.Single(LongRuns.On(Friday, Zone, switches, [], names));

        Assert.Equal(cause, longRun.Cause);
        Assert.Equal("Floor heating", longRun.Name);
    }

    // Runs on the days before Friday. Each one starts at 06:00 UTC, which is 07:00 in Stockholm.
    static IEnumerable<DeviceSwitch> Earlier(int minutes, int count)
    {
        for (var index = 0; index < count; index++)
        {
            foreach (var item in Run(minutes, start: new DateTimeOffset(2026, 11, 2 + index, 6, 0, 0, TimeSpan.Zero)))
            {
                yield return item;
            }
        }
    }

    // One run that is on from the start, and off after the minutes. A run that starts on the Friday is on that day.
    static IEnumerable<DeviceSwitch> Run(int minutes, SwitchCause? cause = null, DateTimeOffset? start = null)
    {
        var on = start ?? new DateTimeOffset(2026, 11, 6, 6, 0, 0, TimeSpan.Zero);
        yield return new DeviceSwitch { TimeUtc = on, EntityId = Heater, State = "on", Cause = cause ?? new SwitchCause(SwitchCauseKinds.Person, null, null) };
        yield return new DeviceSwitch { TimeUtc = on.AddMinutes(minutes), EntityId = Heater, State = "off", MinutesOn = minutes };
    }
}
