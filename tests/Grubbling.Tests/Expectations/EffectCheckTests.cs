using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Expectations;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Expectations;

// A heat pump is switched on and should draw more than 500 W within 5 minutes; a heat pump's offset is raised and its
// leaving water should rise 2 °C within an hour. The tests set the readings and run the check.
public sealed class EffectCheckTests
{
    const string Plug = "sensor.ac_plug_power";
    const string Water = "sensor.leaving_water";
    const string Device = "climate.ac";

    static readonly DateTimeOffset Now = InstructionRig.NowUtc;

    static readonly AdjustmentEffect Power = new() { SensorId = Plug, Above = 500, WithinMinutes = 5 };

    static readonly AdjustmentEffect WaterRise = new() { SensorId = Water, Rise = 2, WithinMinutes = 60 };

    [Fact]
    public async Task AnEffectThatShows_IsDroppedQuietly()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);
        rig.Set(Plug, "3");
        rig.Check.Expect("i1", Device, EffectCheck.SwitchedOn, Power, Now);

        rig.Set(Plug, "820");
        await rig.Check.CheckAsync(Now.AddMinutes(2), CancellationToken.None);
        rig.Set(Plug, "3");
        await rig.Check.CheckAsync(Now.AddMinutes(6), CancellationToken.None);

        Assert.Empty(await rig.WarningsAsync());
        Assert.Empty(rig.Pending.All());
        Assert.Empty(rig.Events.Take());
    }

    [Fact]
    public async Task AnEffectThatDoesNotShowInTime_IsLogged()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);
        rig.Set(Plug, "3");
        rig.Check.Expect("i1", Device, EffectCheck.SwitchedOn, Power, Now);

        await rig.Check.CheckAsync(Now.AddMinutes(4), CancellationToken.None);
        Assert.Empty(await rig.WarningsAsync());

        await rig.Check.CheckAsync(Now.AddMinutes(5), CancellationToken.None);

        var warning = Assert.Single(await rig.WarningsAsync());
        Assert.Equal("Bastu AC was switched on, but AC plug is 3 W, not over 500 W, after 5 minutes.", warning.Message);
        Assert.Equal("i1", warning.InstructionId);
        Assert.Empty(rig.Pending.All());

        var published = Assert.Single(rig.Events.Take());
        Assert.Equal(GrubblingEventKinds.ExpectationMissed, published.Kind);
        Assert.Equal($"{warning.Message} Instruction i1.", published.Text);
    }

    [Fact]
    public async Task ARise_CountsFromTheReadingWhenItBegan()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);
        rig.Set(Water, "30");
        rig.Check.Expect("i1", Device, EffectCheck.Raised, WaterRise, Now);

        rig.Set(Water, "31");
        await rig.Check.CheckAsync(Now.AddMinutes(60), CancellationToken.None);

        var warning = Assert.Single(await rig.WarningsAsync());
        Assert.Equal("Bastu AC was raised, but Leaving water rose 1 °C, not 2 °C, in 60 minutes.", warning.Message);
    }

    [Fact]
    public async Task ARiseThatShows_IsNotLogged()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);
        rig.Set(Water, "30");
        rig.Check.Expect("i1", Device, EffectCheck.Raised, WaterRise, Now);

        rig.Set(Water, "32.5");
        await rig.Check.CheckAsync(Now.AddMinutes(60), CancellationToken.None);

        Assert.Empty(await rig.WarningsAsync());
    }

    // A raise in steps is judged from its first step: the next step neither restarts the time nor moves the baseline.
    [Fact]
    public void ALaterStep_DoesNotRestartTheCheck()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);
        rig.Set(Water, "30");
        rig.Check.Expect("i1", Device, EffectCheck.Raised, WaterRise, Now);

        rig.Set(Water, "31");
        rig.Check.Expect("i1", Device, EffectCheck.Raised, WaterRise, Now.AddMinutes(20));

        var pending = Assert.Single(rig.Pending.All());
        Assert.Equal(30, pending.Baseline);
        Assert.Equal(Now.AddMinutes(60), pending.DueUtc);
    }

    [Fact]
    public async Task ADeviceTheUserTook_IsNotAMiss()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);
        rig.Set(Plug, "3");
        rig.Check.Expect("i1", Device, EffectCheck.SwitchedOn, Power, Now);
        await rig.Overrides.StartOverrideAsync(Device, Now.AddHours(4));

        await rig.Check.CheckAsync(Now.AddMinutes(5), CancellationToken.None);

        Assert.Empty(await rig.WarningsAsync());
        Assert.Empty(rig.Pending.All());
    }

    [Fact]
    public void NoEffect_ExpectsNothing()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);

        rig.Check.Expect("i1", Device, EffectCheck.SwitchedOn, null, Now);

        Assert.Empty(rig.Pending.All());
    }

    // The checks of what the drafter wrote.
    [Theory]
    [InlineData(500, null, 5, null)]
    [InlineData(null, 2, 60, null)]
    [InlineData(500, 2, 5, "effect needs either above or rise, not both and not neither.")]
    [InlineData(null, null, 5, "effect needs either above or rise, not both and not neither.")]
    [InlineData(null, -1, 5, "effect.rise must be more than 0.")]
    [InlineData(500, null, 0, "effect.withinMinutes must be between 1 and 240.")]
    [InlineData(500, null, 241, "effect.withinMinutes must be between 1 and 240.")]
    public void TheDraftedEffect_IsChecked(int? above, int? rise, int minutes, string? problem)
    {
        var effect = new AdjustmentEffect { SensorId = Plug, Above = above, Rise = rise, WithinMinutes = minutes };
        var devices = new Dictionary<string, HomeDevice> { [Plug] = new() { EntityId = Plug, Name = "AC plug", Domain = "sensor" } };
        var findings = new Findings();

        AdjustmentEffectChecks.Check(effect, devices, findings);

        if (problem is null)
        {
            Assert.Empty(findings.Problems);
        }
        else
        {
            Assert.Contains(problem, findings.Problems);
        }
    }

    sealed class Rig
    {
        public Rig(TempDirectory folder)
        {
            var settings = TestSettings.For(folder.Folder);
            Cache = new StateCache();
            Cache.Load([State(Device, "heat", "Bastu AC", null)]);
            Overrides = new OverrideTracker(settings, new FixedTimeProvider(Now));
            Log = new ActionLog(settings, NullLogger<ActionLog>.Instance);
            Pending = new PendingEffects();
            Events = new AgentEvents();
            Check = new EffectCheck(Pending, Cache, Overrides, Log, Events);
        }

        public StateCache Cache { get; }

        public OverrideTracker Overrides { get; }

        public ActionLog Log { get; }

        public PendingEffects Pending { get; }

        public EffectCheck Check { get; }

        public AgentEvents Events { get; }

        public void Set(string entityId, string value)
        {
            var (name, unit) = entityId == Plug ? ("AC plug", "W") : ("Leaving water", "°C");
            Cache.Apply(new StateChange(entityId, null, State(entityId, value, name, unit), "ctx"));
        }

        public async Task<List<LogEntry>> WarningsAsync()
        {
            var entries = await Log.ListAsync(100);
            return entries.Where(entry => entry.Kind == LogKinds.Warning).ToList();
        }

        static EntityState State(string entityId, string state, string name, string? unit)
        {
            var attributes = new Dictionary<string, object> { ["friendly_name"] = name };
            if (unit is not null)
            {
                attributes["unit_of_measurement"] = unit;
            }

            return new EntityState
            {
                EntityId = entityId,
                State = state,
                Attributes = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(attributes))!
            };
        }
    }
}
