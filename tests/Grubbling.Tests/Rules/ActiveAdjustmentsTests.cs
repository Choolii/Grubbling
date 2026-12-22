using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

// One device follows one adjustment, and everybody agrees on which.
public sealed class ActiveAdjustmentsTests
{
    static readonly DateTimeOffset Start = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheOneSwitchedOnLast_HasTheDevice()
    {
        var older = Water("older", hours: 0);
        var newer = Water("newer", hours: 1);
        var other = Water("other", hours: 0, entityId: "climate.heat_pump");
        List<Instruction> all = [older, newer, other, Water("paused", hours: 2, status: InstructionStatus.Paused), new Instruction { Status = InstructionStatus.Active }];

        Assert.Equal([newer, other], ActiveAdjustments.Of(all));
        Assert.Equal([new ReplacedAdjustment(older, newer)], ActiveAdjustments.Replaced(all));
    }

    [Fact]
    public void ANewerPreview_DoesNotTakeTheDeviceFromALiveOne()
    {
        var live = Water("live", hours: 0);
        var preview = Water("preview", hours: 1);
        preview.PreviewOnly = true;

        Assert.Equal([live], ActiveAdjustments.Of([live, preview]));
    }

    [Fact]
    public void TheWarning_SaysThatOnlyOneIsCarriedOut_AndCanBeFoundAgain()
    {
        var warning = Assert.Single(InstructionValidator.FindConflicts(Water("newer", hours: 1), [Water("older", hours: 0)]));

        Assert.EndsWith("Only the one switched on last is carried out.", warning);
        Assert.True(InstructionValidator.IsConflict(warning));
    }

    static Instruction Water(string id, int hours, string status = InstructionStatus.Active, string entityId = "water_heater.tank")
    {
        return new Instruction
        {
            Id = id,
            Text = id,
            Status = status,
            ActivatedUtc = Start.AddHours(hours),
            Adjustment = new Adjustment { EntityId = entityId }
        };
    }
}
