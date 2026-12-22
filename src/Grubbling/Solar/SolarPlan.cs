namespace Grubbling.Solar;

// What the planner needs to count the sun: the forecast, what the home itself uses, and what sold electricity pays.
public sealed record SolarPlan(List<SolarHour> Hours, decimal HomeUseKw, decimal SellPrice);
