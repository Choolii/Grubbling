using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.DayPlans;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The lessons of an adjustment over HTTP: the list, newest first, and forgetting one. Both answer 404 for what is not there.
public sealed class AdjustmentLessonEndpointsTests
{
    static readonly DateOnly Day = new(2026, 11, 5);

    [Fact]
    public async Task GetLessons_IsNotFound_ForAnUnknownInstruction()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync("/api/instructions/zzz99999/lessons");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetLessons_IsEmpty_WhenTheAdjustmentHasNone()
    {
        await using var rig = new PlannerRig();
        await SaveAdjustmentAsync(rig);
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/instructions/abc12345/lessons");

        Assert.Empty(body.EnumerateArray());
    }

    [Fact]
    public async Task GetLessons_ListsTheNewestLearnedFirst_WithTheirDays()
    {
        await using var rig = new PlannerRig();
        await SaveAdjustmentAsync(rig);
        await SaveLessonsAsync(rig,
            new AdjustmentLesson("aaaa1111", "Cools slowly at night.", Day.AddDays(-1)),
            new AdjustmentLesson("bbbb2222", "Over 20.5 in the afternoon.", Day));
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/instructions/abc12345/lessons");

        var lessons = body.EnumerateArray().ToList();
        Assert.Equal(["bbbb2222", "aaaa1111"], lessons.Select(lesson => lesson.GetProperty("id").GetString()));
        Assert.Equal("Over 20.5 in the afternoon.", lessons[0].GetProperty("text").GetString());
        Assert.Equal("2026-11-05", lessons[0].GetProperty("learnedOn").GetString());
    }

    [Fact]
    public async Task DeleteLesson_RemovesIt_AndKeepsTheOthers()
    {
        await using var rig = new PlannerRig();
        await SaveAdjustmentAsync(rig);
        await SaveLessonsAsync(rig,
            new AdjustmentLesson("aaaa1111", "Cools slowly at night.", Day),
            new AdjustmentLesson("bbbb2222", "Over 20.5 in the afternoon.", Day));
        using var client = rig.App.CreateClient();

        var response = await client.DeleteAsync("/api/instructions/abc12345/lessons/aaaa1111");
        var body = await client.GetFromJsonAsync<JsonElement>("/api/instructions/abc12345/lessons");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(["bbbb2222"], body.EnumerateArray().Select(lesson => lesson.GetProperty("id").GetString()));
    }

    [Fact]
    public async Task DeleteLesson_IsNotFound_ForAnUnknownLesson()
    {
        await using var rig = new PlannerRig();
        await SaveAdjustmentAsync(rig);
        using var client = rig.App.CreateClient();

        var response = await client.DeleteAsync("/api/instructions/abc12345/lessons/zzzz9999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeleteLesson_IsNotFound_ForAnUnknownInstruction()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var response = await client.DeleteAsync("/api/instructions/zzz99999/lessons/aaaa1111");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    static async Task SaveAdjustmentAsync(PlannerRig rig)
    {
        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Id = "abc12345",
            Text = "Keep the heat pump low when it is expensive",
            Summary = "Heat pump low when expensive",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = "climate.heat_pump",
                MinValue = 17,
                MaxValue = 21,
                Intent = "Save money"
            }
        });
    }

    static Task SaveLessonsAsync(PlannerRig rig, params AdjustmentLesson[] lessons)
    {
        return rig.Get<AdjustmentLessonStore>().SaveDayAsync(
            Day,
            new Dictionary<string, List<AdjustmentLesson>> { ["abc12345"] = lessons.ToList() },
            new HashSet<string> { "abc12345" });
    }
}
