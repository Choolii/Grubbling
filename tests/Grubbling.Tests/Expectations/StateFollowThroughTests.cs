using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Expectations;
using Grubbling.HomeAssistant;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Expectations;

// Grubbling switches the floor heat on, and two minutes later looks whether it is on. The fake Home Assistant takes every
// call but never changes the state, so the floor heat stays off unless a test puts it on.
public sealed class StateFollowThroughTests
{
    const string TurnOn = "POST /api/services/switch/turn_on";

    static readonly DateTimeOffset Later = InstructionRig.NowUtc + StateFollowThrough.Delay;

    [Fact]
    public async Task ADeviceThatFollowed_IsLeftAlone()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);
        SetFloorHeat(rig, "on");

        await rig.FollowThrough.CheckAsync(Later, CancellationToken.None);

        Assert.Equal([TurnOn], rig.ServiceCalls());
        Assert.Empty(await WarningsAsync(rig));
    }

    [Fact]
    public async Task ADeviceThatDidNotFollow_IsLogged_AndTriedOnceMore()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        await rig.FollowThrough.CheckAsync(Later, CancellationToken.None);

        Assert.Equal([TurnOn, TurnOn], rig.ServiceCalls());
        var warning = Assert.Single(await WarningsAsync(rig));
        Assert.Equal("Floor heating shows off, not on, two minutes after Grubbling asked for it. Grubbling tries once more.", warning.Message);
        Assert.Equal(id, warning.InstructionId);

        // The first miss is tried again, so no agent is started for it yet.
        Assert.Empty(rig.Events.Take());
    }

    // The second try is checked too, but a device that still does not follow is not tried a third time.
    [Fact]
    public async Task ASecondTryThatDidNotFollow_IsLogged_AndNotTriedAgain()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);
        await rig.FollowThrough.CheckAsync(Later, CancellationToken.None);

        await rig.FollowThrough.CheckAsync(Later + StateFollowThrough.Delay, CancellationToken.None);

        Assert.Equal([TurnOn, TurnOn], rig.ServiceCalls());
        var warnings = await WarningsAsync(rig);
        Assert.Equal(2, warnings.Count);
        Assert.Contains(warnings, entry => entry.Message == "Floor heating still shows off, not on, after a second try. Grubbling does not try again.");

        var published = Assert.Single(rig.Events.Take());
        Assert.Equal(GrubblingEventKinds.ExpectationMissed, published.Kind);
        Assert.Equal($"Floor heating still shows off, not on, after a second try. Grubbling does not try again. The call was switch.turn_on, for instruction {id}.", published.Text);
    }

    [Fact]
    public async Task AnUnavailableDevice_GetsTheCallAgain_WhenItComesBack()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        await TryTwiceWhileUnavailableAsync(rig);

        SetFloorHeat(rig, "off");
        await rig.FollowThrough.CheckAsync(Later.AddMinutes(30), CancellationToken.None);

        Assert.Equal([TurnOn, TurnOn, TurnOn], rig.ServiceCalls());
        Assert.Contains(await WarningsAsync(rig), entry => entry.Message.EndsWith("Grubbling tries again if it comes back within an hour."));
    }

    [Fact]
    public async Task ADeviceThatComesBackTooLate_IsLeftAlone()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        await TryTwiceWhileUnavailableAsync(rig);

        SetFloorHeat(rig, "off");
        await rig.FollowThrough.CheckAsync(Later.AddHours(2), CancellationToken.None);

        Assert.Equal([TurnOn, TurnOn], rig.ServiceCalls());
    }

    // A newer call says what the device should do now, so the older one is not sent after it.
    [Fact]
    public async Task ANewerCall_ReplacesTheOneThatWaits()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await TryTwiceWhileUnavailableAsync(rig);
        await rig.Runner.RunAsync(ExecutorRig.Request(id) with { Service = "switch.turn_off" }, CancellationToken.None);

        SetFloorHeat(rig, "off");
        await rig.FollowThrough.CheckAsync(Later.AddMinutes(30), CancellationToken.None);

        Assert.Equal(3, rig.ServiceCalls().Count);
    }

    static async Task<string> TryTwiceWhileUnavailableAsync(ExecutorRig rig)
    {
        var id = await rig.SaveInstructionAsync();
        await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);
        SetFloorHeat(rig, "unavailable");
        await rig.FollowThrough.CheckAsync(Later, CancellationToken.None);
        await rig.FollowThrough.CheckAsync(Later + StateFollowThrough.Delay, CancellationToken.None);
        return id;
    }

    [Fact]
    public async Task NothingIsChecked_BeforeItsTime()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        await rig.FollowThrough.CheckAsync(InstructionRig.NowUtc.AddMinutes(1), CancellationToken.None);

        Assert.Equal([TurnOn], rig.ServiceCalls());
        Assert.Empty(await WarningsAsync(rig));
    }

    // The person switched it back off by hand: their change wins, and it is not a miss.
    [Fact]
    public async Task ADeviceTheUserTook_IsNotAMiss()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);
        await rig.Overrides.StartOverrideAsync("switch.floor_heat", InstructionRig.NowUtc.AddHours(4));

        await rig.FollowThrough.CheckAsync(Later, CancellationToken.None);

        Assert.Equal([TurnOn], rig.ServiceCalls());
        Assert.Empty(await WarningsAsync(rig));
    }

    // Dry run calls nothing, so nothing is expected.
    [Fact]
    public async Task DryRun_ExpectsNothing()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder, dryRun: true);
        var id = await rig.SaveInstructionAsync();
        await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        await rig.FollowThrough.CheckAsync(Later, CancellationToken.None);

        Assert.Empty(await WarningsAsync(rig));
    }

    static void SetFloorHeat(ExecutorRig rig, string state)
    {
        rig.Cache.Apply(new StateChange(
            "switch.floor_heat",
            null,
            new EntityState { EntityId = "switch.floor_heat", State = state, LastChanged = InstructionRig.NowUtc },
            "ctx"));
    }

    static async Task<List<LogEntry>> WarningsAsync(ExecutorRig rig)
    {
        var entries = await rig.Log.ListAsync(100);
        return entries.Where(entry => entry.Kind == LogKinds.Warning).ToList();
    }
}
