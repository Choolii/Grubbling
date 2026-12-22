using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.HomeAssistant;
using Grubbling.Rules;
using Grubbling.Switches;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Executor;

// Runs through the real app container with a fake Home Assistant and the executor's own loops turned off.
// The tests call the executor's steps directly, so the timing is in the test's hands.
public sealed class ExecutorServiceTests
{
    // 2026-11-06 10:00 UTC is 11:00 in Stockholm. Times below are local, as the executor sees them.
    static readonly DateTime Friday = new(2026, 11, 6);

    [Fact]
    public async Task HandleChange_StartsAnOverride_WhenAPersonChangesAPlannedDevice()
    {
        await using var factory = CreateFactory();
        Start(factory);
        var id = await SaveFloorHeatRuleAsync(factory, InstructionStatus.Active);
        await PlanFloorHeatAsync(factory, id);

        await Executor(factory).HandleChangeAsync(FloorHeatChange("off", "on"));

        Assert.True(await Overrides(factory).IsOverriddenAsync("switch.floor_heat", DateTimeOffset.UtcNow));
        var entry = Assert.Single(await Log(factory).ListAsync(10));
        Assert.Equal(LogKinds.Override, entry.Kind);
        Assert.Equal("switch.floor_heat", entry.EntityId);
        Assert.StartsWith("You changed Floor heating by hand. Grubbling leaves it alone until ", entry.Message);
        Assert.Matches(@"until \d{2}:\d{2}\.$", entry.Message);
    }

    [Fact]
    public async Task HandleChange_LeavesADevice_AloneWhenNoRuleOrPlanUsesIt()
    {
        await using var factory = CreateFactory();
        Start(factory);
        await SaveFloorHeatRuleAsync(factory, InstructionStatus.Active);
        var lockChange = new StateChange(
            "lock.garage",
            EntityStates.Create("lock.garage", "locked", ("friendly_name", "Garage lock")),
            EntityStates.Create("lock.garage", "unlocked", ("friendly_name", "Garage lock")),
            "ctx");

        await Executor(factory).HandleChangeAsync(lockChange);

        Assert.Empty(await Overrides(factory).ActiveOverridesAsync(DateTimeOffset.UtcNow));
        Assert.Empty(await Log(factory).ListAsync(10));
    }

    [Fact]
    public async Task HandleChange_IsNotAnOverride_WhenGrubblingMadeTheChange()
    {
        await using var factory = CreateFactory();
        Start(factory);
        var id = await SaveFloorHeatRuleAsync(factory, InstructionStatus.Active);
        await PlanFloorHeatAsync(factory, id);
        Overrides(factory).RememberOwnCall("switch.floor_heat", DateTimeOffset.UtcNow);

        await Executor(factory).HandleChangeAsync(FloorHeatChange("off", "on"));

        Assert.Empty(await Overrides(factory).ActiveOverridesAsync(DateTimeOffset.UtcNow));
        Assert.Empty(await Log(factory).ListAsync(10));
    }

    [Fact]
    public async Task HandleChange_UpdatesTheStateCache()
    {
        await using var factory = CreateFactory();
        Start(factory);

        await Executor(factory).HandleChangeAsync(FloorHeatChange("off", "on"));

        Assert.Equal("on", factory.Services.GetRequiredService<StateCache>().Get("switch.floor_heat")!.State);
    }

    [Fact]
    public async Task HandleChange_RecordsTheSwitch_OfAWatchedDevice()
    {
        await using var factory = CreateFactory();
        Start(factory);
        await SaveFloorHeatRuleAsync(factory, InstructionStatus.Active);

        await Executor(factory).HandleChangeAsync(FloorHeatChange("off", "on"));

        var switches = await factory.Services.GetRequiredService<DeviceSwitchStore>().AllAsync();
        var item = Assert.Single(switches);
        Assert.Equal("switch.floor_heat", item.EntityId);
        Assert.Equal("on", item.State);
    }

    [Fact]
    public async Task RunTick_RunsADuePlannedAction()
    {
        await using var factory = CreateFactory();
        Start(factory);
        var id = await SaveFloorHeatRuleAsync(factory, InstructionStatus.Active);
        await Plan(factory).ReplaceForInstructionAsync(id, [Planned(id, DateTimeOffset.UtcNow.AddMinutes(-1), "Floor heat for the morning")]);

        await Executor(factory).RunTickAsync(Friday.AddHours(10), Friday.AddHours(10));

        var entry = Assert.Single(await Log(factory).ListAsync(10));
        Assert.Equal(LogKinds.Ran, entry.Kind);
        Assert.Equal("Floor heat for the morning", entry.Message);
        Assert.Empty(await Plan(factory).ListAsync());
    }

    [Fact]
    public async Task RunTick_SkipsAPlannedActionThatIsTooLate()
    {
        await using var factory = CreateFactory();
        Start(factory);
        var id = await SaveFloorHeatRuleAsync(factory, InstructionStatus.Active);
        await Plan(factory).ReplaceForInstructionAsync(id, [Planned(id, DateTimeOffset.UtcNow.AddMinutes(-16), "Floor heat for the morning")]);

        await Executor(factory).RunTickAsync(Friday.AddHours(10), Friday.AddHours(10));

        var entry = Assert.Single(await Log(factory).ListAsync(10));
        Assert.Equal(LogKinds.Skipped, entry.Kind);
        Assert.Equal("switch.floor_heat", entry.EntityId);
        Assert.Matches(@"^Skipped switch\.turn_on on switch\.floor_heat: too late, planned for \d{2}:\d{2}\.$", entry.Message);
        Assert.Empty(await Plan(factory).ListAsync());
    }

    [Fact]
    public async Task RunTick_RunsADuePlannedActionOnlyOnce()
    {
        await using var factory = CreateFactory();
        Start(factory);
        var id = await SaveFloorHeatRuleAsync(factory, InstructionStatus.Active);
        await Plan(factory).ReplaceForInstructionAsync(id, [Planned(id, DateTimeOffset.UtcNow.AddMinutes(-1), "once")]);

        await Executor(factory).RunTickAsync(Friday.AddHours(10), Friday.AddHours(10));
        await Executor(factory).RunTickAsync(Friday.AddHours(10), Friday.AddHours(10));

        Assert.Single(await Log(factory).ListAsync(10));
    }

    [Fact]
    public async Task Enqueue_DropsTheOldestChange_WhenTheQueueIsFull_AndKeepsTheNewest()
    {
        // Home Assistant drops a websocket client that falls behind, so the queue must never block the listener.
        await using var factory = CreateFactory();
        Start(factory);
        var executor = Executor(factory);

        for (var index = 0; index <= ExecutorService.ChangeCapacity; index++)
        {
            executor.Enqueue(new StateChange("switch.floor_heat", null, null, index.ToString()));
        }

        Assert.Equal(ExecutorService.ChangeCapacity, executor.Queue.Count);
        Assert.True(executor.Queue.TryRead(out var oldest));
        Assert.Equal("1", oldest.ContextId);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 10)]
    [InlineData(2, 30)]
    [InlineData(3, 60)]
    [InlineData(20, 60)]
    public void BackoffFor_GrowsAndStopsAtOneMinute(int failures, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), ExecutorService.BackoffFor(failures));
    }

    // ---- helpers ----

    static GrubblingAppFactory CreateFactory()
    {
        var routes = new Dictionary<string, FakeRoute>
        {
            ["/api/template"] = new FakeRoute(HttpStatusCode.OK, "[\"switch.floor_heat\",\"Bathroom\"]"),
            ["/api/config"] = new FakeRoute(HttpStatusCode.OK, "{\"time_zone\":\"Europe/Stockholm\"}")
        };

        return new GrubblingAppFactory(HttpStatusCode.OK, InstructionRig.HomeStates, routes)
        {
            ChangeSettings = settings => settings.DryRun = false
        };
    }

    // A time rule at 06:30 that switches the floor heat on, the way an activated instruction is stored.
    static async Task<string> SaveFloorHeatRuleAsync(GrubblingAppFactory factory, string status)
    {
        var rule = new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" },
            Actions = [new RuleAction { Service = "switch.turn_on", EntityId = "switch.floor_heat" }]
        };

        return await SaveRuleAsync(factory, rule, "Floor heat on at 06:30", status);
    }

    // A planned floor heat run. Grubbling only owns a device that a goal or a planned action uses, and a rule does not
    // count any more, because Home Assistant runs it.
    static async Task PlanFloorHeatAsync(GrubblingAppFactory factory, string id)
    {
        await Plan(factory).ReplaceForInstructionAsync(id, [Planned(id, DateTimeOffset.UtcNow.AddHours(1), "Floor heat for the morning")]);
    }

    static async Task<string> SaveRuleAsync(GrubblingAppFactory factory, Rule rule, string summary, string status = InstructionStatus.Active)
    {
        var instruction = new Instruction { Text = summary, Summary = summary, Status = status, Rule = rule };
        await factory.Services.GetRequiredService<InstructionStore>().SaveAsync(instruction);
        return instruction.Id;
    }

    // The change happened just now, so it is judged against our own calls made a moment before.
    static StateChange FloorHeatChange(string oldState, string newState)
    {
        var changed = DateTimeOffset.UtcNow;
        return new StateChange(
            "switch.floor_heat",
            EntityStates.Create("switch.floor_heat", oldState, ("friendly_name", "Floor heating")) with { LastChanged = changed.AddSeconds(-1) },
            EntityStates.Create("switch.floor_heat", newState, ("friendly_name", "Floor heating")) with { LastChanged = changed },
            "ctx");
    }

    // Starts the app and loads the state cache, the way the app does after its first reload.
    static void Start(GrubblingAppFactory factory)
    {
        factory.CreateClient();
        factory.Services.GetRequiredService<StateCache>().Load(InstructionRig.HomeStateList());
    }

    static PlannedAction Planned(string instructionId, DateTimeOffset atUtc, string reason)
    {
        return new PlannedAction
        {
            InstructionId = instructionId,
            AtUtc = atUtc,
            Service = "switch.turn_on",
            EntityId = "switch.floor_heat",
            Reason = reason
        };
    }

    static ExecutorService Executor(GrubblingAppFactory factory) => factory.Services.GetRequiredService<ExecutorService>();

    static OverrideTracker Overrides(GrubblingAppFactory factory) => factory.Services.GetRequiredService<OverrideTracker>();

    static ActionLog Log(GrubblingAppFactory factory) => factory.Services.GetRequiredService<ActionLog>();

    static PlanQueue Plan(GrubblingAppFactory factory) => factory.Services.GetRequiredService<PlanQueue>();
}
