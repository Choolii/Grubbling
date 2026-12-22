using System.Globalization;
using Grubbling.DayPlans;
using Grubbling.Planner;

namespace Grubbling.Web;

// The plan as the page reads it. Times are local "HH:mm", and each step names its day, so a step for tomorrow is not
// mistaken for one today. Day is the plan's own day in the home's zone. Adjustments says what Grubbling does with each
// adjustment now, in words, for the card of that instruction.
public sealed record DayPlanView(
    string Day,
    string Trigger,
    string Outlook,
    bool FromAi,
    string? ModelName,
    List<DayPlanStepView> Steps,
    List<DayPlanPeriodView> Periods,
    List<DayPlanStrike> Struck,
    List<DayPlanWatch> Watch,
    List<AdjustmentStateView> Adjustments)
{
    const string DayFormat = "yyyy-MM-dd";

    // quotaLines says where each quota stands, by instruction id. They join the states, so the card shows them the same way.
    public static DayPlanView Of(DayPlan plan, TimeZoneInfo zone, List<AdjustmentRecord> records, List<AdjustmentStateView>? quotaLines = null)
    {
        return new DayPlanView(
            Day: plan.Day.ToString(DayFormat, CultureInfo.InvariantCulture),
            Trigger: plan.Trigger,
            Outlook: plan.Outlook,
            FromAi: plan.FromAi,
            ModelName: plan.ModelName,
            Steps: plan.Steps.Select(step => StepOf(step, zone)).ToList(),
            Periods: plan.Periods.Select(period => PeriodOf(period, zone)).ToList(),
            Struck: plan.Struck,
            Watch: plan.Watch,
            Adjustments: [.. StatesOf(records, zone), .. quotaLines ?? []]);
    }

    // Only the records that say something. A record that changed nothing and was not skipped says nothing.
    static List<AdjustmentStateView> StatesOf(List<AdjustmentRecord> records, TimeZoneInfo zone)
    {
        var states = new List<AdjustmentStateView>();
        foreach (var record in records)
        {
            var text = AdjustmentWords.StateLine(record, zone);
            if (text is not null)
            {
                states.Add(new AdjustmentStateView(record.InstructionId, text));
            }
        }

        return states;
    }

    // A period names its day like a step, so one that starts on tomorrow is not read as today.
    static DayPlanPeriodView PeriodOf(DayPlanPeriod period, TimeZoneInfo zone)
    {
        return new DayPlanPeriodView(
            Date: TimeZoneInfo.ConvertTime(period.StartUtc, zone).ToString(DayFormat, CultureInfo.InvariantCulture),
            Start: PlanText.Clock(period.StartUtc, zone),
            End: PlanText.Clock(period.EndUtc, zone),
            Kind: period.Kind);
    }

    static DayPlanStepView StepOf(DayPlanStep step, TimeZoneInfo zone)
    {
        return new DayPlanStepView(
            InstructionId: step.InstructionId,
            EntityId: step.EntityId,
            Date: TimeZoneInfo.ConvertTime(step.StartUtc, zone).ToString(DayFormat, CultureInfo.InvariantCulture),
            Start: PlanText.Clock(step.StartUtc, zone),
            End: PlanText.Clock(step.EndUtc, zone),
            Value: step.Value,
            Reason: step.Reason,
            TurnsOn: step.TurnsOn);
    }
}

public sealed record DayPlanStepView(
    string InstructionId,
    string EntityId,
    string Date,
    string Start,
    string End,
    decimal Value,
    string Reason,
    bool TurnsOn);

// A stretch the AI marked on the chart. Kind is "expensive" or "cheap".
public sealed record DayPlanPeriodView(string Date, string Start, string End, string Kind);

// One line about an adjustment's device now, such as "Now: lowered to 20 °C until 20:00, then back to 21 °C.".
public sealed record AdjustmentStateView(string InstructionId, string Text);
