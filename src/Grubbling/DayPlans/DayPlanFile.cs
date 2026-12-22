namespace Grubbling.DayPlans;

// The whole content of dayplan.json. JsonFile needs a class with a parameterless constructor, so the plan sits in one.
public sealed class DayPlanFile
{
    public DayPlan? Plan { get; set; }
}
