using Grubbling.Agents;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Agents;

// What the home needs: an instruction's entity, the price sensor, and what the day plan watches. A needed entity stays on,
// so storage never offers to disable it.
public sealed class NeededEntitiesTests
{
    const string Sauna = "switch.sauna_heater";
    const string Voltage = "sensor.plug_voltage";
    const string PriceSensor = "sensor.nordpool";
    const string Outdoor = "sensor.outdoor_temperature";
    const string Unrelated = "sensor.spare_thing";

    [Fact]
    public void AGoalsDevice_IsNeeded_WithTheInstructionAsTheReason()
    {
        var needs = NeedsWith(new Instruction
        {
            Text = "Keep the sauna dry",
            Goal = new Goal { EntityId = Sauna }
        });

        Assert.Equal("Used by the instruction \"Keep the sauna dry\"", NeededEntities.ReasonFor(Sauna, needs));
    }

    // An entity that only starts a rule is still used, so the rule keeps working.
    [Fact]
    public void ARulesTrigger_IsNeeded_EvenWhenItIsOnlyATrigger()
    {
        var needs = NeedsWith(new Instruction
        {
            Text = "Warn when the voltage drops",
            Rule = new Rule { Trigger = new RuleTrigger { Type = "state", EntityId = Voltage, Below = 200 } }
        });

        Assert.Equal("Used by the instruction \"Warn when the voltage drops\"", NeededEntities.ReasonFor(Voltage, needs));
    }

    // A paused instruction may be resumed, so its entities are still needed.
    [Fact]
    public void APausedInstruction_StillCounts()
    {
        var needs = NeedsWith(new Instruction
        {
            Text = "Heat the floor",
            Status = InstructionStatus.Paused,
            Goal = new Goal { EntityId = Sauna }
        });

        Assert.NotNull(NeededEntities.ReasonFor(Sauna, needs));
    }

    [Fact]
    public void ThePriceSensor_IsNeeded()
    {
        var needs = new NeedInputs([], PriceSensor, []);

        Assert.Equal("The day plan's price sensor", NeededEntities.ReasonFor(PriceSensor, needs));
    }

    [Fact]
    public void AnEntityTheDayPlanWatches_IsNeeded()
    {
        var needs = new NeedInputs([], null, [Outdoor]);

        Assert.Equal("Watched by the day plan", NeededEntities.ReasonFor(Outdoor, needs));
    }

    [Fact]
    public void AnUnrelatedEntity_IsNotNeeded()
    {
        var needs = NeedsWith(new Instruction { Text = "Heat the floor", Goal = new Goal { EntityId = Sauna } });

        Assert.Null(NeededEntities.ReasonFor(Unrelated, needs));
    }

    // Find gives a reason only for the entities that are needed, and one lookup covers the whole list.
    [Fact]
    public void Find_ReturnsOnlyTheNeededEntities()
    {
        var needs = new NeedInputs(
            [new Instruction { Text = "Keep the sauna dry", Goal = new Goal { EntityId = Sauna } }],
            PriceSensor,
            [Outdoor]);

        var found = NeededEntities.Find([Sauna, PriceSensor, Outdoor, Unrelated], needs);

        Assert.Equal(3, found.Count);
        Assert.Equal("Watched by the day plan", found[Outdoor]);
        Assert.False(found.ContainsKey(Unrelated));
    }

    static NeedInputs NeedsWith(params Instruction[] instructions)
    {
        return new NeedInputs(instructions, null, []);
    }
}
