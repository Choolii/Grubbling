using Xunit;

namespace Grubbling.Tests.Simulation;

// The day plan over several days: made by the AI, checked by code, carried out on the heat pump and undone again.
public sealed class DayPlanSimulationTests
{
    static readonly DateOnly Monday = new(2026, 11, 9);

    static readonly DateTimeOffset End = SimulationClock.Midnight(Monday.AddDays(3));

    [Fact]
    public async Task TheHeatPump_IsLowInEveryPeak_AndBackAtItsSettingOtherwise()
    {
        await using var simulation = await DayPlanSimulation.StartAsync(Monday);

        await simulation.RunUntilAsync(End);

        Assert.All(simulation.Readings, reading =>
        {
            var expected = DayPlanSimulation.IsPeak(reading.AtUtc) ? DayPlanSimulation.Lowered : DayPlanSimulation.Normal;
            Assert.True(expected == reading.Setting, $"{SimulationClock.ToLocal(reading.AtUtc):ddd HH:mm} was {reading.Setting}, not {expected}.");
        });

        // Down and up again, twice a day.
        Assert.Equal(3 * 4, simulation.Home.Calls.Count);
    }

    [Fact]
    public async Task ACoolRoom_KeepsTheHeatPumpAtItsSetting()
    {
        await using var simulation = await DayPlanSimulation.StartAsync(Monday);
        simulation.Home.SetTemperature(DayPlanSimulation.LivingRoom, "18.5");

        await simulation.RunUntilAsync(End);

        Assert.Empty(simulation.Home.Calls);
    }

    [Fact]
    public async Task ARoomThatTurnsCoolInAPeak_EndsTheLowering()
    {
        await using var simulation = await DayPlanSimulation.StartAsync(Monday);
        await simulation.RunUntilAsync(SimulationClock.At(Monday, new TimeOnly(18, 0)));
        Assert.Equal(DayPlanSimulation.Lowered, simulation.Home.SettingOf(DayPlanSimulation.HeatPump));

        simulation.Home.SetTemperature(DayPlanSimulation.LivingRoom, "18.5");
        await simulation.RunUntilAsync(SimulationClock.At(Monday, new TimeOnly(18, 30)));

        Assert.Equal(DayPlanSimulation.Normal, simulation.Home.SettingOf(DayPlanSimulation.HeatPump));
    }

    [Fact]
    public async Task WithoutAnAnswerFromTheAi_TheHeatPumpIsLeftAlone()
    {
        await using var simulation = await DayPlanSimulation.StartAsync(Monday);
        simulation.AiAnswers = false;

        await simulation.RunUntilAsync(End);

        Assert.Empty(simulation.Home.Calls);
    }
}
