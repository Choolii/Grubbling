using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Agents;
using Grubbling.Checks;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Planner;
using Grubbling.Reviews;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Reviews;

// The daily review with the planner's clock and a fake AI. Yesterday is made once, from 01:00 local time. The facts are
// kept even when the AI fails, and a failed note is not asked again.
public sealed class DayReviewRunnerTests
{
    // 00:30 local on Friday 6 November, before the review time.
    static readonly DateTimeOffset BeforeOneOClock = PlannerRig.Utc(5, 23, 30);

    // 01:05 local on Friday 6 November, after the review time. The review is of Thursday 5 November.
    static readonly DateTimeOffset AfterOneOClock = PlannerRig.Utc(6, 0, 5);

    static readonly DateOnly Yesterday = new(2026, 11, 5);

    const string NoteReply = """{"note":"The water heater was ready.","suggestions":[]}""";

    [Fact]
    public async Task NothingIsMade_BeforeOneOClock()
    {
        await using var rig = new PlannerRig(BeforeOneOClock);
        rig.ForgetReviews();

        await Runner(rig).RunDueAsync(await Zone(rig), default);

        Assert.Empty((await Store(rig).LoadAsync()).Days);
    }

    [Fact]
    public async Task YesterdayIsMade_OnceAfterOneOClock()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(NoteReply));

        await Runner(rig).RunDueAsync(await Zone(rig), default);
        await Runner(rig).RunDueAsync(await Zone(rig), default);

        var review = Assert.Single((await Store(rig).LoadAsync()).Days);
        Assert.Equal(Yesterday, review.Day);
        Assert.Equal("The water heater was ready.", review.AiNote);
        Assert.Single(rig.App.LlmHandler.Calls);
    }

    [Fact]
    public async Task AfterARestart_OnlyYesterdayIsMade_OlderDaysAreNot()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(NoteReply));

        await Runner(rig).RunDueAsync(await Zone(rig), default);

        Assert.Equal([Yesterday], (await Store(rig).LoadAsync()).Days.Select(day => day.Day));
    }

    [Fact]
    public async Task ThePlannerPass_MakesYesterdaysReview()
    {
        await using var rig = new PlannerRig();
        rig.ForgetReviews();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(NoteReply));

        await rig.Get<PlannerService>().PlanDueAsync();

        Assert.Equal(Yesterday, Assert.Single((await Store(rig).LoadAsync()).Days).Day);
    }

    [Fact]
    public async Task TheFacts_ComeFromTheGoalChecksOfThatDay()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        var deadline = new DateTimeOffset(2026, 11, 5, 5, 30, 0, TimeSpan.Zero);
        await rig.Get<GoalCheckStore>().AddAsync(new GoalCheck
        {
            InstructionId = "abc12345",
            EntityId = PlannerRig.Heater,
            DeadlineUtc = deadline,
            Met = true,
            NeededHours = 2m,
            RanHours = 2m
        });

        var review = await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        Assert.Equal("1 of 1 goals met · no problems", review.Score);
        Assert.True(Assert.Single(review.Goals).Met);
    }

    [Fact]
    public async Task AFailedCall_KeepsTheFacts_AndIsNotAskedAgain()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.InternalServerError, "{}");

        await Runner(rig).RunDueAsync(await Zone(rig), default);
        await Runner(rig).RunDueAsync(await Zone(rig), default);

        var review = Assert.Single((await Store(rig).LoadAsync()).Days);
        Assert.Null(review.AiNote);
        Assert.Single(rig.App.LlmHandler.Calls);
        Assert.Single(rig.App.Warnings.MessagesFrom(typeof(ReviewNoteWriter).FullName!));
    }

    [Fact]
    public async Task AnAnswerThatCannotBeUsed_IsRetriedOnce_ThenKeptWithoutANote()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions("not json", "still not json"));

        await Runner(rig).RunDueAsync(await Zone(rig), default);

        var review = Assert.Single((await Store(rig).LoadAsync()).Days);
        Assert.Null(review.AiNote);
        Assert.Equal(2, rig.App.LlmHandler.Calls.Count);
        Assert.Contains("Your answer could not be used: ", rig.App.LlmHandler.Body);
    }

    [Fact]
    public async Task WithoutAnAiModel_TheFactsAreKept_AndNothingIsAskedOrWarned()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        var store = rig.Get<ProviderStore>();
        var providers = await store.LoadAsync();
        await store.DeleteAsync(providers.Providers[0].Id);

        await Runner(rig).RunDueAsync(await Zone(rig), default);

        var review = Assert.Single((await Store(rig).LoadAsync()).Days);
        Assert.Null(review.AiNote);
        Assert.Empty(rig.App.LlmHandler.Calls);
        Assert.Empty(rig.App.Warnings.MessagesFrom(typeof(ReviewNoteWriter).FullName!));
    }

    // The agents that wait for the daily review hear about it once it is saved, with the day it is for.
    [Fact]
    public async Task TheReviewDone_IsPublished_OnceItsNoteIsSaved()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(NoteReply));

        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        var published = Assert.Single(rig.Get<AgentEvents>().Take());
        Assert.Equal(GrubblingEventKinds.ReviewDone, published.Kind);
        Assert.Equal("The review of 2026-11-05 is saved.", published.Text);
    }

    // The note is a bonus. A home with no working AI still has its review, and the agents still hear about it.
    [Fact]
    public async Task TheReviewDone_IsPublished_EvenWhenTheNoteFails()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.InternalServerError, "{}");

        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        var published = Assert.Single(rig.Get<AgentEvents>().Take());
        Assert.Equal(GrubblingEventKinds.ReviewDone, published.Kind);
    }

    [Fact]
    public async Task Remaking_ReplacesTheDay_AndItsNote()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(
            HttpStatusCode.OK,
            FakeLlm.Completions(
                """{"note":"First note.","suggestions":[]}""",
                """{"note":"Second note.","suggestions":[]}"""));

        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);
        var remade = await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        Assert.Equal("Second note.", remade.AiNote);
        var review = Assert.Single((await Store(rig).LoadAsync()).Days);
        Assert.Equal("Second note.", review.AiNote);
    }

    // The AI reads the day's timeline with its note, so what happened and why is in the input, not only the score.
    [Fact]
    public async Task TheAiInput_CarriesTheDaysTimeline()
    {
        await using var rig = new PlannerRig(AfterOneOClock);
        rig.ForgetReviews();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(NoteReply));
        await rig.Get<ActionLog>().AddAsync(new LogEntry
        {
            TimeUtc = new DateTimeOffset(2026, 11, 5, 9, 0, 0, TimeSpan.Zero),
            Kind = LogKinds.Ran,
            InstructionId = "abc12345",
            EntityId = PlannerRig.Heater,
            Service = "switch.turn_on",
            Message = "Floor heat before the shower",
            Details = [new LogDetail("Service", "switch.turn_on")]
        });

        await Runner(rig).RemakeAsync(Yesterday, await Zone(rig), default);

        Assert.Contains("Turn on Water heater", rig.App.LlmHandler.Body);
        Assert.Contains("Floor heat before the shower", rig.App.LlmHandler.Body);
    }

    static DayReviewRunner Runner(PlannerRig rig)
    {
        return rig.Get<DayReviewRunner>();
    }

    static DayReviewStore Store(PlannerRig rig)
    {
        return rig.Get<DayReviewStore>();
    }

    static async Task<TimeZoneInfo> Zone(PlannerRig rig)
    {
        return await rig.Get<HomeClock>().TryZoneAsync() ?? throw new InvalidOperationException("No zone.");
    }
}
