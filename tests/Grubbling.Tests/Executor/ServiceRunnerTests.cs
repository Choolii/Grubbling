using System.Net;
using System.Text.Json;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Executor;

public sealed class ServiceRunnerTests
{
    // 10:00 UTC is 11:00 in Stockholm. A 3-hour override from then ends at 13:00 UTC, which is 14:00 local.
    const string ResumesAt = "14:00";

    [Fact]
    public async Task Run_CallsService_AndLogsTheReasonAsRan()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        Assert.Equal(ActionOutcome.Ran, outcome);
        Assert.Equal(["POST /api/services/switch/turn_on"], rig.ServiceCalls());
        Assert.Contains("\"entity_id\":\"switch.floor_heat\"", rig.Handler.Body);

        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal(LogKinds.Ran, entry.Kind);
        Assert.Equal("Floor heat before the shower", entry.Message);
        Assert.Equal(id, entry.InstructionId);
        Assert.Equal("switch.floor_heat", entry.EntityId);
        Assert.Equal("switch.turn_on", entry.Service);
    }

    [Fact]
    public async Task Run_SendsExtraData_WithTheEntity()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        var data = new Dictionary<string, JsonElement>
        {
            ["brightness"] = JsonSerializer.SerializeToElement(120)
        };

        await rig.Runner.RunAsync(ExecutorRig.Request(id, data: data), CancellationToken.None);

        Assert.Contains("\"brightness\":120", rig.Handler.Body);
        Assert.Contains("\"entity_id\":\"switch.floor_heat\"", rig.Handler.Body);
    }

    [Fact]
    public async Task Run_NotifyAction_NeedsNoEntity()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        var data = new Dictionary<string, JsonElement>
        {
            ["message"] = JsonSerializer.SerializeToElement("Water is hot")
        };

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id, "notify.phone", entityId: null, data: data), CancellationToken.None);

        Assert.Equal(ActionOutcome.Ran, outcome);
        Assert.Equal(["POST /api/services/notify/phone"], rig.ServiceCalls());
        Assert.DoesNotContain("entity_id", rig.Handler.Body);
        Assert.Contains("\"message\":\"Water is hot\"", rig.Handler.Body);
    }

    [Fact]
    public async Task Run_Skips_WhenDataNamesAnotherDevice()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        var data = new Dictionary<string, JsonElement>
        {
            ["device_id"] = JsonSerializer.SerializeToElement("abc123")
        };

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id, data: data), CancellationToken.None);

        Assert.Equal(ActionOutcome.Skipped, outcome);
        Assert.Empty(rig.ServiceCalls());
        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Contains("'device_id' is not allowed", entry.Message);
    }

    [Fact]
    public async Task Run_Skips_WhenInstructionIsPaused()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync(InstructionStatus.Paused);

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        Assert.Equal(ActionOutcome.Skipped, outcome);
        Assert.Empty(rig.ServiceCalls());
        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal(LogKinds.Skipped, entry.Kind);
        Assert.Contains("the instruction is no longer active", entry.Message);
    }

    [Fact]
    public async Task Run_Skips_WhenInstructionWasDeleted()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request("gone1234"), CancellationToken.None);

        Assert.Equal(ActionOutcome.Skipped, outcome);
        Assert.Empty(rig.ServiceCalls());
        Assert.Contains("no longer active", (await rig.Log.ListAsync(10)).Single().Message);
    }

    // A goal planned before the user protected the device must still not switch it.
    [Fact]
    public async Task Run_SkipsAndLogs_WhenTheUserProtectedTheDeviceAfterThePlan()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        await rig.Homes.SaveProfileAsync(new DeviceProfile { EntityId = "switch.floor_heat", IsProtected = true });

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        Assert.Equal(ActionOutcome.Skipped, outcome);
        Assert.Empty(rig.ServiceCalls());
        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal(LogKinds.Skipped, entry.Kind);
        Assert.Equal("Floor heating is protected, so Grubbling did not switch it.", entry.Message);
    }

    [Theory]
    [InlineData("switch.turn_on", "switch.nope", "not a device in your home")]
    [InlineData("lock.unlock", "lock.garage", "is protected")]
    [InlineData("switch.reset", "switch.floor_heat", "not an allowed service")]
    [InlineData("light.turn_on", "switch.floor_heat", "cannot run on")]
    public async Task Run_Skips_WhenTheHomeNoLongerAllowsTheAction(string service, string entityId, string expectedReason)
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id, service, entityId), CancellationToken.None);

        Assert.Equal(ActionOutcome.Skipped, outcome);
        Assert.Empty(rig.ServiceCalls());
        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal(LogKinds.Skipped, entry.Kind);
        Assert.Contains(expectedReason, entry.Message);
    }

    [Fact]
    public async Task Run_Overridden_WhenTheUserChangedTheDeviceByHand()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        await rig.Overrides.StartOverrideAsync("switch.floor_heat", OverrideTracker.DefaultUntil(InstructionRig.NowUtc));

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        Assert.Equal(ActionOutcome.Overridden, outcome);
        Assert.Empty(rig.ServiceCalls());
        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal(LogKinds.Override, entry.Kind);
        Assert.Contains("you changed switch.floor_heat by hand", entry.Message);
        Assert.Contains($"resumes at {ResumesAt}", entry.Message);
    }

    [Fact]
    public async Task Run_Calls_WhenTheOverrideHasEnded()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        await rig.Overrides.StartOverrideAsync("switch.floor_heat", InstructionRig.NowUtc.AddMinutes(-1));

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        Assert.Equal(ActionOutcome.Ran, outcome);
        Assert.Single(rig.ServiceCalls());
    }

    [Fact]
    public async Task Run_DryRun_LogsWhatItWouldDo_AndCallsNothing()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder, dryRun: true);
        var id = await rig.SaveInstructionAsync();

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        Assert.Equal(ActionOutcome.DryRun, outcome);
        Assert.Empty(rig.ServiceCalls());
        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal(LogKinds.DryRun, entry.Kind);
        Assert.Equal("Would call switch.turn_on on switch.floor_heat: Floor heat before the shower", entry.Message);
    }

    [Fact]
    public async Task Run_Ran_NamesTheServiceTargetAndPlannedTime()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        var planned = InstructionRig.NowUtc.AddMinutes(-5);

        await rig.Runner.RunAsync(ExecutorRig.Request(id) with { PlannedUtc = planned }, CancellationToken.None);

        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Contains(new LogDetail("Service", "switch.turn_on"), entry.Details!);
        Assert.Contains(new LogDetail("Target", "switch.floor_heat"), entry.Details!);
        // 09:55 UTC is 10:55 in Stockholm.
        Assert.Contains(new LogDetail("Planned", "10:55"), entry.Details!);
    }

    [Fact]
    public async Task Run_Failed_NamesTheError()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        rig.Routes["/api/services/switch/turn_on"] = new FakeRoute(HttpStatusCode.InternalServerError, "{\"message\":\"busy\"}");

        await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal(LogKinds.Failed, entry.Kind);
        Assert.Contains(entry.Details!, detail => detail.Label == "Error" && detail.Value.Length > 0);
    }

    [Fact]
    public async Task Run_DryRun_SaysNothingWasSwitched()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder, dryRun: true);
        var id = await rig.SaveInstructionAsync();

        await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Contains(new LogDetail("Mode", "dry run, nothing was switched"), entry.Details!);
    }

    [Fact]
    public async Task Run_Overridden_SaysHowLongGrubblingHoldsBack()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        await rig.Overrides.StartOverrideAsync("switch.floor_heat", OverrideTracker.DefaultUntil(InstructionRig.NowUtc));

        await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Contains(new LogDetail("Holds back until", ResumesAt), entry.Details!);
    }

    [Fact]
    public async Task Run_DryRun_StillRunsTheChecks()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder, dryRun: true);
        var id = await rig.SaveInstructionAsync();

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id, "switch.reset"), CancellationToken.None);

        Assert.Equal(ActionOutcome.Skipped, outcome);
    }

    [Fact]
    public async Task Run_RetriesAfterAFailure_AndRunsOnTheSecondTry()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        rig.Routes["/api/services/switch/turn_on"] = new FakeRoute(
            (HttpStatusCode.InternalServerError, "busy"),
            (HttpStatusCode.OK, "[]"));
        var id = await rig.SaveInstructionAsync();

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        Assert.Equal(ActionOutcome.Ran, outcome);
        Assert.Equal(2, rig.ServiceCalls().Count);
        Assert.Equal([TimeSpan.FromSeconds(2)], rig.Waits);
    }

    [Fact]
    public async Task Run_Fails_AfterThreeAttempts_AndLogsTheError()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        rig.Routes["/api/services/switch/turn_on"] = new FakeRoute(HttpStatusCode.InternalServerError, "busy");
        var id = await rig.SaveInstructionAsync();

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        Assert.Equal(ActionOutcome.Failed, outcome);
        Assert.Equal(3, rig.ServiceCalls().Count);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10)], rig.Waits);
        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Equal(LogKinds.Failed, entry.Kind);
        Assert.StartsWith("switch.turn_on on switch.floor_heat failed after 3 attempts: ", entry.Message);
        Assert.Contains("status 500", entry.Message);
    }

    [Fact]
    public async Task Run_DoesNotRetry_WhenHomeAssistantRejectsTheRequest()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        rig.Routes["/api/services/switch/turn_on"] = new FakeRoute(HttpStatusCode.BadRequest, "bad data");
        var id = await rig.SaveInstructionAsync();

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        Assert.Equal(ActionOutcome.Failed, outcome);
        Assert.Single(rig.ServiceCalls());
        Assert.Empty(rig.Waits);
        var entry = Assert.Single(await rig.Log.ListAsync(10));
        Assert.Contains("failed after 1 attempt: ", entry.Message);
    }

    // A restore puts back a setting Grubbling changed, so it still goes through after the instruction was paused.
    [Fact]
    public async Task Restore_RunsAfterTheInstructionWasPaused()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync(InstructionStatus.Paused);

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id) with { IsRestore = true }, CancellationToken.None);

        Assert.Equal(ActionOutcome.Ran, outcome);
        Assert.Single(rig.ServiceCalls());
    }

    // The protection and the override still hold for a restore, so a person's choice is never overwritten.
    [Fact]
    public async Task Restore_IsStillHeldBack_WhenTheUserChangedTheDeviceByHand()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync(InstructionStatus.Paused);
        await rig.Overrides.StartOverrideAsync("switch.floor_heat", OverrideTracker.DefaultUntil(InstructionRig.NowUtc));

        var outcome = await rig.Runner.RunAsync(ExecutorRig.Request(id) with { IsRestore = true }, CancellationToken.None);

        Assert.Equal(ActionOutcome.Overridden, outcome);
        Assert.Empty(rig.ServiceCalls());
    }

    // The log keeps the temperature a call sets, so the timeline can say what it was set to.
    [Fact]
    public void SettingOf_GivesTheTemperature_WhenTheCallSetsOne()
    {
        var data = new Dictionary<string, JsonElement>
        {
            ["temperature"] = JsonSerializer.SerializeToElement(20.5m)
        };

        var detail = Assert.Single(ActionDetails.SettingOf(data));
        Assert.Equal(new LogDetail("Temperature", "20.5 °C"), detail);
    }

    [Fact]
    public void SettingOf_GivesNothing_WhenTheCallSetsNoTemperature()
    {
        Assert.Empty(ActionDetails.SettingOf(new Dictionary<string, JsonElement>()));
        Assert.Empty(ActionDetails.SettingOf(null));
    }

    [Fact]
    public async Task Run_RemembersItsOwnCall_SoTheStateChangeIsNotAnOverride()
    {
        using var folder = new TempDirectory();
        var rig = new ExecutorRig(folder);
        var id = await rig.SaveInstructionAsync();
        await rig.Runner.RunAsync(ExecutorRig.Request(id), CancellationToken.None);

        // The change is judged by when the value changed, so the event time decides, not the time it is handled.
        StateChange ChangedAt(DateTimeOffset changed)
        {
            return new StateChange(
                "switch.floor_heat",
                EntityStates.Create("switch.floor_heat", "off"),
                EntityStates.Create("switch.floor_heat", "on") with { LastChanged = changed },
                "ctx1");
        }

        Assert.False(rig.Overrides.IsManualChange(ChangedAt(InstructionRig.NowUtc.AddSeconds(5))));
        Assert.True(rig.Overrides.IsManualChange(ChangedAt(InstructionRig.NowUtc.AddSeconds(31))));
    }
}
