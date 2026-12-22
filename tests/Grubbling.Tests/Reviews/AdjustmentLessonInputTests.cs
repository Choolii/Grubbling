using System.Text.Json;
using Grubbling.DayPlans;
using Grubbling.Reviews;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Reviews;

// What the lessons prompt reads, built from the day's review. An adjustment that did not run has no reviews, but it is still asked about.
public sealed class AdjustmentLessonInputTests
{
    static readonly DateOnly Day = new(2026, 11, 5);

    static readonly Dictionary<string, Dictionary<string, HourTemperature>> NoTemperatures = [];

    [Fact]
    public void Make_CarriesTheDeviceTemperatureByHour_ForAnAdjustmentThatHasOne()
    {
        var temperatures = new Dictionary<string, Dictionary<string, HourTemperature>>
        {
            ["abc12345"] = new() { ["06"] = new HourTemperature(23m, 47m), ["07"] = new HourTemperature(46m, 47.5m) }
        };

        var input = AdjustmentLessonInput.Make(new DayReview { Day = Day }, "timeline", [Adjustment("abc12345")], Current(), temperatures);

        var hours = Assert.Single(input.Adjustments).TemperatureByHour!;
        Assert.Equal(new HourTemperature(23m, 47m), hours["06"]);
        Assert.Equal(new HourTemperature(46m, 47.5m), hours["07"]);
    }

    // A sharp drop from 47 to 23 is someone using the hot water, and the lessons read the drop in the json they get.
    [Fact]
    public void Json_ShowsTheTemperatureByHour_WithLowAndHigh_ForAWaterTank()
    {
        var temperatures = new Dictionary<string, Dictionary<string, HourTemperature>>
        {
            ["abc12345"] = new() { ["19"] = new HourTemperature(23m, 47m) }
        };
        var input = AdjustmentLessonInput.Make(new DayReview { Day = Day }, "timeline", [Adjustment("abc12345")], Current(), temperatures);

        var json = JsonSerializer.Serialize(input, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        using var document = JsonDocument.Parse(json);
        var adjustment = document.RootElement.GetProperty("adjustments")[0];
        var hour = adjustment.GetProperty("temperatureByHour").GetProperty("19");
        Assert.Equal(23m, hour.GetProperty("low").GetDecimal());
        Assert.Equal(47m, hour.GetProperty("high").GetDecimal());
    }

    [Fact]
    public void Make_LeavesTheTemperatureByHourOut_ForADeviceThatReportsNone()
    {
        var input = AdjustmentLessonInput.Make(new DayReview { Day = Day }, "timeline", [Adjustment("abc12345")], Current(), NoTemperatures);

        Assert.Null(Assert.Single(input.Adjustments).TemperatureByHour);

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(input, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var adjustment = document.RootElement.GetProperty("adjustments")[0];
        Assert.False(adjustment.TryGetProperty("temperatureByHour", out _));
    }

    [Fact]
    public void Make_GivesEachAdjustmentItsOwnLowerings()
    {
        var review = new DayReview
        {
            Day = Day,
            Adjustments = [Lowering("abc12345"), Lowering("abc12345"), Lowering("zzz99999")]
        };

        var input = AdjustmentLessonInput.Make(review, "timeline", [Adjustment("abc12345"), Adjustment("def67890")], Current(), NoTemperatures);

        var first = input.Adjustments.Single(item => item.InstructionId == "abc12345");
        Assert.Equal(2, first.Reviews.Count);
        var second = input.Adjustments.Single(item => item.InstructionId == "def67890");
        Assert.Empty(second.Reviews);
    }

    [Fact]
    public void Make_CarriesTheTextIntentAndLimits_OfTheAdjustment()
    {
        var review = new DayReview { Day = Day };

        var input = AdjustmentLessonInput.Make(review, "timeline", [Adjustment("abc12345")], Current(), NoTemperatures);

        var adjustment = Assert.Single(input.Adjustments);
        Assert.Equal("Keep it low when it is expensive", adjustment.Text);
        Assert.Equal("Save money", adjustment.Intent);
        Assert.Equal(17m, adjustment.MinValue);
        Assert.Equal(21m, adjustment.MaxValue);
        Assert.Equal(19m, adjustment.GuardBelow);
    }

    [Fact]
    public void Make_CarriesTheLessonsTheAdjustmentHasNow()
    {
        var review = new DayReview { Day = Day };
        var lessons = new Dictionary<string, List<AdjustmentLesson>>
        {
            ["abc12345"] = [new AdjustmentLesson("aaaa1111", "Cools slowly at night.", Day)]
        };

        var input = AdjustmentLessonInput.Make(review, "timeline", [Adjustment("abc12345")], lessons, NoTemperatures);

        var lesson = Assert.Single(Assert.Single(input.Adjustments).Lessons);
        Assert.Equal("aaaa1111", lesson.Id);
        Assert.Equal("Cools slowly at night.", lesson.Text);
    }

    [Fact]
    public void Make_CarriesTheTimelineAndTheDaysNote()
    {
        var review = new DayReview { Day = Day, AiNote = "The heat pump ran less than planned." };

        var input = AdjustmentLessonInput.Make(review, "08:00 [plan] Lower the heat pump", [Adjustment("abc12345")], Current(), NoTemperatures);

        Assert.Equal(Day, input.Day);
        Assert.Equal("08:00 [plan] Lower the heat pump", input.Timeline);
        Assert.Equal("The heat pump ran less than planned.", input.Note);
    }

    [Fact]
    public void Make_GivesNoNote_WhenTheDayHasNone()
    {
        var input = AdjustmentLessonInput.Make(new DayReview { Day = Day }, "timeline", [Adjustment("abc12345")], Current(), NoTemperatures);

        Assert.Null(input.Note);
    }

    static Dictionary<string, List<AdjustmentLesson>> Current()
    {
        return new Dictionary<string, List<AdjustmentLesson>> { ["abc12345"] = [], ["def67890"] = [] };
    }

    static Instruction Adjustment(string id)
    {
        return new Instruction
        {
            Id = id,
            Text = "Keep it low when it is expensive",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = "climate.heat_pump",
                MinValue = 17,
                MaxValue = 21,
                GuardBelow = 19m,
                Intent = "Save money"
            }
        };
    }

    static AdjustmentReview Lowering(string instructionId)
    {
        return new AdjustmentReview
        {
            InstructionId = instructionId,
            EntityId = "climate.heat_pump",
            How = "restored",
            AppliedValue = 18m,
            ReturnValue = 21m
        };
    }
}
