using System.Text.Json.Serialization;
using Grubbling.DayPlans;
using Grubbling.Rules;

namespace Grubbling.Reviews;

// What the AI reads to write the lessons of one day: the adjustments that have a new day to learn from, what each one did
// that day, what it has learned so far, the day's timeline and the day's note. Built by code and sent as JSON. Pure.
public sealed record AdjustmentLessonInput(
    DateOnly Day,
    List<AdjustmentForLessons> Adjustments,
    string Timeline,
    string? Note)
{
    // due holds the adjustments to learn from, and current holds each of them with its lessons now. temperatures holds the
    // device's own temperature through the day, for the adjustments whose device reports one.
    public static AdjustmentLessonInput Make(
        DayReview review,
        string timeline,
        List<Instruction> due,
        IReadOnlyDictionary<string, List<AdjustmentLesson>> current,
        IReadOnlyDictionary<string, Dictionary<string, HourTemperature>> temperatures)
    {
        var adjustments = due
            .Select(instruction => AdjustmentOf(instruction, review, current, temperatures))
            .ToList();

        return new AdjustmentLessonInput(review.Day, adjustments, timeline, review.AiNote);
    }

    static AdjustmentForLessons AdjustmentOf(
        Instruction instruction,
        DayReview review,
        IReadOnlyDictionary<string, List<AdjustmentLesson>> current,
        IReadOnlyDictionary<string, Dictionary<string, HourTemperature>> temperatures)
    {
        var adjustment = instruction.Adjustment!;
        var lowerings = review.Adjustments
            .Where(item => item.InstructionId == instruction.Id)
            .ToList();

        return new AdjustmentForLessons(
            InstructionId: instruction.Id,
            Text: instruction.Text,
            Intent: adjustment.Intent,
            MinValue: adjustment.MinValue,
            MaxValue: adjustment.MaxValue,
            GuardBelow: adjustment.GuardBelow,
            Reviews: lowerings,
            Lessons: current.GetValueOrDefault(instruction.Id) ?? [],
            TemperatureByHour: temperatures.GetValueOrDefault(instruction.Id));
    }
}

// One adjustment as the lessons prompt sees it. Reviews is empty when nothing ran that day. TemperatureByHour is the device's
// own temperature through the day, "HH" to its lowest and highest reading. It is left out for a device that reports none.
public sealed record AdjustmentForLessons(
    string InstructionId,
    string Text,
    string Intent,
    decimal MinValue,
    decimal MaxValue,
    decimal? GuardBelow,
    List<AdjustmentReview> Reviews,
    List<AdjustmentLesson> Lessons,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, HourTemperature>? TemperatureByHour = null);
