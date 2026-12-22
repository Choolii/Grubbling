using Grubbling.Solar;

namespace Grubbling.Planner;

// The power side of one goal's plan: what its device draws, the most the planned devices may draw together (null for no
// limit), the runs of the other devices, and the sun when it counts. A device whose draw is not known has no PlanPower, so it is planned by price alone.
public sealed record PlanPower(decimal DeviceKw, decimal? MaxKw, List<PlannedLoad> Others, SolarPlan? Solar = null)
{
    // Every run that touches the time counts in full, so the answer is never too low.
    public decimal OthersKwAt(DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        return Others
            .Where(load => load.StartUtc < toUtc && load.EndUtc > fromUtc)
            .Sum(load => load.PowerKw);
    }

    // The goals come before the day plan for the sun, because the day plan is made from what they leave (see DayPlanSolar).
    public decimal OtherGoalsKwAt(DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        return Others
            .Where(load => !load.FromDayPlan && load.StartUtc < toUtc && load.EndUtc > fromUtc)
            .Sum(load => load.PowerKw);
    }
}
