using Grubbling.Agents;
using Grubbling.Automations;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.Rules;
using Grubbling.Settings;
using Grubbling.Switches;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Switches;

// Who turned a watched device on or off, and how long it was on. The recorder runs on real stores in a temp folder.
public sealed class DeviceSwitchRecorderTests
{
    static readonly DateTimeOffset Start = new(2026, 11, 6, 9, 0, 0, TimeSpan.Zero);
    const string Heater = "switch.floor_heat";

    [Fact]
    public async Task OnThenOff_RecordsTheMinutesTheDeviceWasOn()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);

        await rig.Recorder.HandleAsync(Change(Heater, "off", "on", Start), default);
        await rig.Recorder.HandleAsync(Change(Heater, "on", "off", Start.AddMinutes(125)), default);

        var items = await rig.Switches.AllAsync();
        Assert.Equal(["on", "off"], items.Select(item => item.State));
        Assert.Equal(125, items[1].MinutesOn);
    }

    [Fact]
    public async Task AnOffWithNoKnownOn_HasNoMinutes()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);

        await rig.Recorder.HandleAsync(Change(Heater, "on", "off", Start), default);

        Assert.Null(Assert.Single(await rig.Switches.AllAsync()).MinutesOn);
    }

    [Fact]
    public async Task AChangeBackFromUnavailable_IsNotASwitch()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);

        await rig.Recorder.HandleAsync(Change(Heater, "unavailable", "on", Start), default);

        Assert.Empty(await rig.Switches.AllAsync());
    }

    [Fact]
    public async Task AChangeToUnavailable_IsNotASwitch()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);

        await rig.Recorder.HandleAsync(Change(Heater, "on", "unavailable", Start), default);

        Assert.Empty(await rig.Switches.AllAsync());
    }

    [Fact]
    public async Task ADeviceNoInstructionUses_IsNotRecorded()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);

        await rig.Recorder.HandleAsync(Change("switch.kitchen_light", "off", "on", Start), default);

        Assert.Empty(await rig.Switches.AllAsync());
    }

    [Fact]
    public async Task ADeviceANewInstructionUses_IsRecordedFromThenOn()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);
        await rig.Recorder.HandleAsync(Change("switch.kitchen_light", "off", "on", Start), default);

        await rig.Instructions.SaveAsync(new Instruction
        {
            Summary = "Kitchen light",
            Status = InstructionStatus.Active,
            Goal = new Goal { EntityId = "switch.kitchen_light", RunHours = 1m, ReadyBy = ["06:30"] }
        });
        await rig.Recorder.HandleAsync(Change("switch.kitchen_light", "on", "off", Start.AddMinutes(5)), default);

        Assert.Equal("switch.kitchen_light", Assert.Single(await rig.Switches.AllAsync()).EntityId);
    }

    [Fact]
    public async Task AnAutomationChange_IsCausedByItsContext()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);
        rig.Contexts.Remember(new AutomationFired("morning_coffee", "automation.morning_coffee", "ctx-a", "Morning coffee"));

        await rig.Recorder.HandleAsync(Change(Heater, "off", "on", Start, contextId: "ctx-a"), default);

        var cause = Assert.Single(await rig.Switches.AllAsync()).Cause;
        Assert.Equal(new SwitchCause(SwitchCauseKinds.Automation, "Morning coffee", null), cause);
    }

    [Fact]
    public async Task AnAutomationChange_IsCausedByItsParentContext()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);
        rig.Contexts.Remember(new AutomationFired("morning_coffee", "automation.morning_coffee", "ctx-a", "Morning coffee"));

        await rig.Recorder.HandleAsync(Change(Heater, "off", "on", Start, contextId: "ctx-child", parentId: "ctx-a"), default);

        var cause = Assert.Single(await rig.Switches.AllAsync()).Cause;
        Assert.Equal("Morning coffee", cause.Name);
        Assert.Equal(SwitchCauseKinds.Automation, cause.Kind);
    }

    [Fact]
    public async Task AGrubblingRuleChange_NamesTheRuleByItsSummary()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);
        var instruction = new Instruction { Summary = "Floor heat at most 2 h", Status = InstructionStatus.Active, Rule = FloorHeatRule() };
        await rig.Instructions.SaveAsync(instruction);
        rig.Contexts.Remember(new AutomationFired(AutomationBuilder.IdFor(instruction.Id), "automation.grubbling", "ctx-r", "Grubbling: Floor heat at most 2 h"));

        await rig.Recorder.HandleAsync(Change(Heater, "off", "on", Start, contextId: "ctx-r"), default);

        var cause = Assert.Single(await rig.Switches.AllAsync()).Cause;
        Assert.Equal(new SwitchCause(SwitchCauseKinds.Automation, "Floor heat at most 2 h", instruction.Id), cause);
    }

    [Fact]
    public async Task AChangeGrubblingMade_IsNotBlamedOnAPerson_EvenWithAUserId()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);
        rig.Overrides.RememberOwnCall(Heater, Start);

        // Home Assistant can give Grubbling's own calls the user of its token, so a user id alone does not make it a person.
        await rig.Recorder.HandleAsync(Change(Heater, "off", "on", Start.AddSeconds(1), user: "token-owner"), default);

        Assert.Equal(SwitchCauseKinds.Grubbling, Assert.Single(await rig.Switches.AllAsync()).Cause.Kind);
    }

    [Fact]
    public async Task AChangeWithAUserId_IsAPerson()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);

        await rig.Recorder.HandleAsync(Change(Heater, "off", "on", Start, user: "someone"), default);

        Assert.Equal(SwitchCauseKinds.Person, Assert.Single(await rig.Switches.AllAsync()).Cause.Kind);
    }

    [Fact]
    public async Task AChangeWithNothingSet_IsTheDeviceItself()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);

        await rig.Recorder.HandleAsync(Change(Heater, "off", "on", Start), default);

        Assert.Equal(SwitchCauseKinds.Device, Assert.Single(await rig.Switches.AllAsync()).Cause.Kind);
    }

    [Fact]
    public async Task AnAutomationForgottenAfterTenMinutes_IsNotBlamedAnymore()
    {
        using var folder = new TempDirectory();
        var time = new ManualTimeProvider(Start);
        var rig = await SwitchRig.CreateAsync(folder, time);
        rig.Contexts.Remember(new AutomationFired("morning_coffee", "automation.morning_coffee", "ctx-a", "Morning coffee"));
        time.Now = Start.AddMinutes(10);

        await rig.Recorder.HandleAsync(Change(Heater, "off", "on", Start.AddMinutes(10), contextId: "ctx-a", user: "someone"), default);

        Assert.Equal(SwitchCauseKinds.Person, Assert.Single(await rig.Switches.AllAsync()).Cause.Kind);
    }

    // A limit turns the device off, and the agents that wait for a limit hear about it with the device and the limit's name.
    [Fact]
    public async Task ALimitTurningADeviceOff_IsPublished_ForTheAgents()
    {
        using var folder = new TempDirectory();
        var rig = await SwitchRig.CreateAsync(folder);
        var instruction = new Instruction { Summary = "Floor heat at most 2 h", Status = InstructionStatus.Active, Rule = LimitRule() };
        await rig.Instructions.SaveAsync(instruction);
        rig.Contexts.Remember(new AutomationFired(AutomationBuilder.IdFor(instruction.Id), "automation.grubbling", "ctx-l", "Grubbling: Floor heat at most 2 h"));

        await rig.Recorder.HandleAsync(Change(Heater, "on", "off", Start, contextId: "ctx-l"), default);

        var published = Assert.Single(rig.Events.Take());
        Assert.Equal(GrubblingEventKinds.LimitHit, published.Kind);
        Assert.Equal("switch.floor_heat was turned off by Floor heat at most 2 h", published.Text);
    }

    static Rule LimitRule()
    {
        return new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = Heater, To = "on", ForMinutes = 120 },
            Actions = [new RuleAction { Service = "switch.turn_off", EntityId = Heater }]
        };
    }

    static Rule FloorHeatRule()
    {
        return new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" },
            Actions = [new RuleAction { Service = "switch.turn_on", EntityId = Heater }]
        };
    }

    static StateChange Change(
        string entityId,
        string? oldState,
        string newState,
        DateTimeOffset at,
        string contextId = "ctx-own",
        string? parentId = null,
        string? user = null)
    {
        return new StateChange(
            entityId,
            oldState is null ? null : EntityStates.Create(entityId, oldState) with { LastChanged = at.AddMinutes(-1) },
            EntityStates.Create(entityId, newState) with { LastChanged = at },
            contextId,
            parentId,
            user);
    }

    // The stores and causes, wired the way the executor wires them. A goal on the floor heat makes it a watched device.
    sealed class SwitchRig
    {
        SwitchRig(GrubblingSettings settings, TimeProvider time)
        {
            Instructions = new InstructionStore(settings);
            Switches = new DeviceSwitchStore(settings);
            Contexts = new AutomationContexts(time);
            Overrides = new OverrideTracker(settings, time);
            Events = new AgentEvents();
            Recorder = new DeviceSwitchRecorder(
                new WatchedDevices(Instructions),
                Switches,
                new SwitchCauses(Contexts, Overrides, Instructions),
                Instructions,
                Events);
        }

        public InstructionStore Instructions { get; }

        public AgentEvents Events { get; }

        public DeviceSwitchStore Switches { get; }

        public AutomationContexts Contexts { get; }

        public OverrideTracker Overrides { get; }

        public DeviceSwitchRecorder Recorder { get; }

        public static async Task<SwitchRig> CreateAsync(TempDirectory folder, TimeProvider? time = null)
        {
            var settings = TestSettings.For(folder.Folder);
            var rig = new SwitchRig(settings, time ?? new FixedTimeProvider(Start));
            await rig.Instructions.SaveAsync(new Instruction
            {
                Summary = "Floor heat",
                Status = InstructionStatus.Active,
                Goal = new Goal { EntityId = Heater, RunHours = 1m, ReadyBy = ["06:30"] }
            });

            return rig;
        }
    }
}
