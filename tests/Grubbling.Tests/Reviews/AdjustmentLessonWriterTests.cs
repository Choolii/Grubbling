using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Reviews;

// The lessons written after a daily review, through the review runner with a fake AI. The review's note is the first AI
// call of a review, and the lessons are the second. A failure of the lessons leaves the review as it was.
public sealed class AdjustmentLessonWriterTests
{
    // 01:05 local on Friday 6 November, after the review time. The review is of Thursday 5 November.
    static readonly DateTimeOffset AfterOneOClock = PlannerRig.Utc(6, 0, 5);

    static readonly DateOnly Yesterday = new(2026, 11, 5);

    const string NoteReply = """{"note":"The water heater was ready.","suggestions":[]}""";

    [Fact]
    public async Task TheLessons_AreSaved_AfterTheNote()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(NoteReply, LessonsReply(instruction.Id, "The bedroom is over 20.5 °C in the afternoon.")));

        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        var lesson = Assert.Single(await Store(rig).ListAsync(instruction.Id));
        Assert.Equal("The bedroom is over 20.5 °C in the afternoon.", lesson.Text);
        Assert.Equal(Yesterday, lesson.LearnedOn);
        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
    }

    [Fact]
    public async Task WithoutAnActiveAdjustment_NoLessonsAreAsked()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(NoteReply));

        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        Assert.Single(rig.App.LlmHandler.Calls);
        Assert.Empty(await Store(rig).LoadAsync());
    }

    // A paused adjustment is not running, so it is not asked about either.
    [Fact]
    public async Task APausedAdjustment_IsNotAskedAbout()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        await SaveAdjustmentAsync(rig, InstructionStatus.Paused);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(NoteReply));

        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        Assert.Single(rig.App.LlmHandler.Calls);
    }

    // The same day is learned once. The planner makes a day's review once, so this is the writer called again for it.
    [Fact]
    public async Task TheSameDay_IsLearnedOnce()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(NoteReply, LessonsReply(instruction.Id, "Once.")));
        var review = await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        var noTemperatures = new Dictionary<string, Dictionary<string, HourTemperature>>();
        await rig.Get<AdjustmentLessonWriter>().WriteAsync(review, "timeline", noTemperatures, remade: false, default);

        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
    }

    // "Make it now" learns the day again, so the lessons follow the remade review.
    [Fact]
    public async Task MakeItNow_LearnsTheDayAgain()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(
            HttpStatusCode.OK,
            FakeLlm.Completions(
                NoteReply,
                LessonsReply(instruction.Id, "First."),
                NoteReply,
                LessonsReply(instruction.Id, "Second.")));

        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);
        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        var lesson = Assert.Single(await Store(rig).ListAsync(instruction.Id));
        Assert.Equal("Second.", lesson.Text);
        Assert.Equal(4, rig.App.LlmHandler.Calls.Count);
    }

    // Remaking an older day must not overwrite what was learned from a newer one.
    [Fact]
    public async Task RemakingAnOlderDay_DoesNotOverwriteANewerDay()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        var instruction = await SaveAdjustmentAsync(rig);
        await Store(rig).SaveDayAsync(
            new DateOnly(2026, 11, 6),
            new Dictionary<string, List<AdjustmentLesson>> { [instruction.Id] = [new AdjustmentLesson("aaaa1111", "Newer.", new DateOnly(2026, 11, 6))] },
            new HashSet<string> { instruction.Id });
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(NoteReply, LessonsReply(instruction.Id, "Older.")));

        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        Assert.Equal(["Newer."], (await Store(rig).ListAsync(instruction.Id)).Select(lesson => lesson.Text));
        Assert.Single(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task ABadAnswer_IsRetriedOnce_WithTheReason()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(
            HttpStatusCode.OK,
            FakeLlm.Completions(NoteReply, "not json", LessonsReply(instruction.Id, "Fixed.")));

        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        Assert.Equal(["Fixed."], (await Store(rig).ListAsync(instruction.Id)).Select(lesson => lesson.Text));
        Assert.Equal(3, rig.App.LlmHandler.Calls.Count);
        Assert.Contains("Your answer could not be used: ", rig.App.LlmHandler.Body);
    }

    // The AI failing must not lose the review: its facts are kept, and only the lessons are missing and logged.
    [Fact]
    public async Task AnAiFailure_KeepsTheReview_SavesNoLessons_AndLogsAWarning()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        var instruction = await SaveAdjustmentAsync(rig);
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.InternalServerError, "{}");

        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        Assert.Equal(Yesterday, Assert.Single((await rig.Get<DayReviewStore>().LoadAsync()).Days).Day);
        Assert.Empty(await Store(rig).ListAsync(instruction.Id));
        Assert.Single(rig.App.Warnings.MessagesFrom(typeof(AdjustmentLessonWriter).FullName!));
    }

    static string LessonsReply(string instructionId, string text)
    {
        return $$"""{"adjustments":[{"instructionId":"{{instructionId}}","lessons":[{"id":null,"text":"{{text}}"}]}]}""";
    }

    static async Task<Instruction> SaveAdjustmentAsync(PlannerRig rig, string status = InstructionStatus.Active)
    {
        var instruction = new Instruction
        {
            Text = "Keep the heat pump low when it is expensive",
            Summary = "Heat pump low when expensive",
            Status = status,
            Adjustment = new Adjustment
            {
                EntityId = "climate.heat_pump",
                MinValue = 17,
                MaxValue = 21,
                Intent = "Save money when electricity is expensive"
            }
        };

        await rig.Get<InstructionStore>().SaveAsync(instruction);
        return instruction;
    }

    static DayReviewRunner Runner(PlannerRig rig)
    {
        return rig.Get<DayReviewRunner>();
    }

    static AdjustmentLessonStore Store(PlannerRig rig)
    {
        return rig.Get<AdjustmentLessonStore>();
    }

    static async Task<TimeZoneInfo> Zone(PlannerRig rig)
    {
        return await rig.Get<HomeClock>().TryZoneAsync() ?? throw new InvalidOperationException("No zone.");
    }
}
