using Grubbling.Checks;
using Grubbling.Executor;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Switches;
using Grubbling.Timeline;
using Xunit;

namespace Grubbling.Tests.Timeline;

// The timeline of one local day, from what is stored. Local days are in the home's zone, Europe/Stockholm, one hour ahead in
// November. LocalAt writes a time in that zone, so each test reads like the clock on the wall.
public sealed class TimelineBuilderTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
    static readonly DateOnly Friday = new(2026, 11, 6);
    static readonly DateOnly Thursday = new(2026, 11, 5);

    [Fact]
    public void EachSource_BecomesItsTypeAndTint()
    {
        var entries = new List<LogEntry>
        {
            Log(LogKinds.Plan, LocalAt(6, 1), "Planned heater: 1 run."),
            Log(LogKinds.Ran, LocalAt(6, 2), "Floor heat before the shower", service: "switch.turn_on"),
            Log(LogKinds.DryRun, LocalAt(6, 3), "Would call switch.turn_on", service: "switch.turn_on"),
            Log(LogKinds.Ran, LocalAt(6, 4), "Rule: Floor heat on", service: null),
            Log(LogKinds.Skipped, LocalAt(6, 5), "Skipped: too late", service: "switch.turn_on"),
            Log(LogKinds.Failed, LocalAt(6, 6), "Failed after 3 attempts", service: "switch.turn_on"),
            Log(LogKinds.Override, LocalAt(6, 7), "You changed the heater by hand."),
            Log(LogKinds.Paused, LocalAt(6, 8), "Fired too often."),
            Log(LogKinds.Learned, LocalAt(6, 9), "The price sensor changed.", entityId: "sensor.nordpool"),
            Log(LogKinds.Warning, LocalAt(6, 10), "The rule did not run.")
        };

        var events = TimelineBuilder.Build(Friday, Zone, Sources(entries: entries));

        Assert.Equal(
            [
                (TimelineTypes.Decision, TimelineTints.Info),
                (TimelineTypes.Action, TimelineTints.Good),
                (TimelineTypes.Action, TimelineTints.Neutral),
                (TimelineTypes.Problem, TimelineTints.Bad),
                (TimelineTypes.Problem, TimelineTints.Bad),
                (TimelineTypes.Manual, TimelineTints.Neutral),
                (TimelineTypes.Manual, TimelineTints.Neutral),
                (TimelineTypes.Price, TimelineTints.Info),
                (TimelineTypes.Problem, TimelineTints.Bad)
            ],
            events.Select(item => (item.Type, item.Tint)));
    }

    [Fact]
    public void ARanAction_IsNamedByItsDeviceFriendlyName()
    {
        var entries = new List<LogEntry> { Log(LogKinds.Ran, LocalAt(6, 2), "Floor heat before the shower", service: "switch.turn_on") };

        var action = Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources(entries: entries)));

        Assert.Equal("Turn on Water heater", action.Title);
        Assert.Equal("Floor heat before the shower", action.Why);
    }

    [Fact]
    public void ADryRun_IsTitledWouldAndNeutral()
    {
        var entries = new List<LogEntry> { Log(LogKinds.DryRun, LocalAt(6, 2), "Would call", service: "switch.turn_on") };

        var action = Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources(entries: entries)));

        Assert.Equal("Would turn on Water heater", action.Title);
        Assert.Equal(TimelineTints.Neutral, action.Tint);
    }

    [Fact]
    public void ADeviceWithNoKnownName_IsShownByItsEntityId()
    {
        var entries = new List<LogEntry> { Log(LogKinds.Ran, LocalAt(6, 2), "Run", service: "switch.turn_on", entityId: "switch.gone") };

        var action = Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources(entries: entries)));

        Assert.Equal("Turn on switch.gone", action.Title);
    }

    [Fact]
    public void ARuleFiringOnly_IsShownFromTheRuleRuns()
    {
        var entries = new List<LogEntry> { Log(LogKinds.Ran, LocalAt(6, 4), "Rule: Floor heat on", service: null) };

        Assert.Empty(TimelineBuilder.Build(Friday, Zone, Sources(entries: entries)));
    }

    [Fact]
    public void APlanWithRuns_SaysHowManyAndWhenTheNextStarts()
    {
        var plan = Log(LogKinds.Plan, LocalAt(6, 1), "Planned heater: 2 runs.") with
        {
            Blocks = [new LogBlock(LocalAt(6, 19), LocalAt(6, 21)), new LogBlock(LocalAt(7, 2), LocalAt(7, 4))],
            Details = [new LogDetail("Chosen", "19:00–21:00, 02:00–04:00")]
        };

        var decision = Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources(entries: [plan])));

        Assert.Equal("Planned Water heater", decision.Title);
        Assert.Equal("2 runs, next at Fri 19:00.", decision.Why);
        Assert.Equal(plan.Blocks, decision.Blocks);
        Assert.Equal(plan.Details, decision.Details);
    }

    [Fact]
    public void APlanWithNoRuns_SaysSo()
    {
        var plan = Log(LogKinds.Plan, LocalAt(6, 1), "Planned heater: no run in the plan.");

        var decision = Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources(entries: [plan])));

        Assert.Equal("No run in the plan.", decision.Why);
    }

    [Fact]
    public void AGoalCheck_IsPlacedAtItsDeadline_AndSaysMetOrMissed()
    {
        var met = Check(LocalAt(6, 6, 30), met: true, ranHours: 2m);
        var missed = Check(LocalAt(6, 18), met: false, ranHours: 1m);

        var events = TimelineBuilder.Build(Friday, Zone, Sources(checks: [met, missed]));

        Assert.Equal(["Deadline 06:30 met ✓", "Deadline 18:00 missed ✗"], events.Select(item => item.Title));
        Assert.Equal([TimelineTints.Good, TimelineTints.Bad], events.Select(item => item.Tint));
        Assert.Equal(LocalAt(6, 6, 30), events[0].TimeUtc);
        Assert.Equal("Water heater ran 1 of 2 h before the deadline.", events[1].Why);
    }

    [Fact]
    public void AGoalCheck_KeepsTheRanHoursCostAndSavingInItsDetails()
    {
        var check = Check(LocalAt(6, 6, 30), met: true, ranHours: 2m) with
        {
            AveragePrice = 0.41m,
            Cost = 0.82m,
            Saved = 1.10m,
            Unit = "SEK/kWh"
        };

        var item = Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources(checks: [check])));

        Assert.Contains(new LogDetail("Ran", "2 h"), item.Details);
        Assert.Contains(new LogDetail("Average price", "0.41 SEK/kWh"), item.Details);
        Assert.Contains(new LogDetail("Cost", "0.82 SEK"), item.Details);
        Assert.Contains(new LogDetail("Saved", "1.10 SEK"), item.Details);
    }

    [Fact]
    public void ARuleFired_WithEveryDeviceFollowing_IsGood()
    {
        var run = Run(LocalAt(6, 5, 30), [Action("switch.turn_on", followed: true)]);

        var item = Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources(runs: [run])));

        Assert.Equal("Rule fired: Floor heat on at 06:30.", item.Title);
        Assert.Equal("1 of 1 device action followed.", item.Why);
        Assert.Equal(TimelineTints.Good, item.Tint);
        Assert.Equal([new LogDetail("Action", "turn on Water heater: followed")], item.Details);
    }

    [Fact]
    public void ARuleFired_WithADeviceNotFollowing_IsBadAndSaysWhatItIs()
    {
        var run = Run(LocalAt(6, 5, 30), [Action("switch.turn_on", followed: true), Action("switch.turn_off", followed: false, actual: "on")]);

        var item = Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources(runs: [run])));

        Assert.Equal("1 of 2 device actions followed.", item.Why);
        Assert.Equal(TimelineTints.Bad, item.Tint);
        Assert.Contains(new LogDetail("Action", "turn off Water heater: did not follow, it is on"), item.Details);
    }

    [Fact]
    public void ARuleWhoseDevicesWereNotJudged_IsNeutralAndNeverFollowed()
    {
        var run = Run(LocalAt(6, 5, 30), [Action("notify.phone", followed: null, entityId: null)]);

        var item = Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources(runs: [run])));

        Assert.Equal("Its actions were not judged.", item.Why);
        Assert.Equal(TimelineTints.Neutral, item.Tint);
    }

    [Fact]
    public void AMissedTimeRule_IsBadAndSaysItDidNotRun()
    {
        var run = new RuleRun { InstructionId = "abc12345", FiredUtc = LocalAt(6, 6, 30), Missed = true };

        var item = Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources(runs: [run])));

        Assert.Equal("Rule did not run: Floor heat on at 06:30.", item.Title);
        Assert.Equal("It should have run at 06:30 and did not.", item.Why);
        Assert.Equal(TimelineTints.Bad, item.Tint);
    }

    [Fact]
    public void TheReviewOfTheDay_IsPlacedAtWhenItWasMade()
    {
        var review = Review(Friday, createdUtc: LocalAt(6, 14, 20));

        var item = Assert.Single(TimelineBuilder.Build(Friday, Zone, Sources(review: review)));

        Assert.Equal(TimelineTypes.Review, item.Type);
        Assert.Equal(LocalAt(6, 14, 20), item.TimeUtc);
        Assert.Equal("1 of 1 goals met · no problems", item.Why);
    }

    [Fact]
    public void AReviewMadeTheNextDay_IsPlacedAt2359OfTheDayItReviews()
    {
        var review = Review(Thursday, createdUtc: LocalAt(6, 1, 5));

        var events = TimelineBuilder.Build(Thursday, Zone, Sources(review: review));

        Assert.Equal(LocalAt(5, 23, 59), Assert.Single(events).TimeUtc);
    }

    [Fact]
    public void AReview_IsOnlyOnTheDayItReviews()
    {
        var review = Review(Thursday, createdUtc: LocalAt(6, 1, 5));

        Assert.Empty(TimelineBuilder.Build(Friday, Zone, Sources(review: review)));
    }

    [Fact]
    public void AMomentJustBeforeMidnight_BelongsToThatDay()
    {
        var entries = new List<LogEntry>
        {
            Log(LogKinds.Ran, LocalAt(5, 23, 30), "Late on Thursday", service: "switch.turn_on"),
            Log(LogKinds.Ran, LocalAt(6, 0, 30), "Just after midnight", service: "switch.turn_on")
        };

        var thursday = TimelineBuilder.Build(Thursday, Zone, Sources(entries: entries));
        var friday = TimelineBuilder.Build(Friday, Zone, Sources(entries: entries));

        Assert.Equal("Late on Thursday", Assert.Single(thursday).Why);
        Assert.Equal("Just after midnight", Assert.Single(friday).Why);
    }

    [Fact]
    public void Repeats_AreKeptByTheBuilder()
    {
        var entries = new List<LogEntry>
        {
            Log(LogKinds.Ran, LocalAt(6, 2), "Run", service: "switch.turn_on"),
            Log(LogKinds.Ran, LocalAt(6, 2, 1), "Run", service: "switch.turn_on")
        };

        var events = TimelineBuilder.Build(Friday, Zone, Sources(entries: entries));

        Assert.Equal(2, events.Count);
    }

    [Fact]
    public void Events_AreInTimeOrder()
    {
        var entries = new List<LogEntry>
        {
            Log(LogKinds.Warning, LocalAt(6, 9), "Later"),
            Log(LogKinds.Warning, LocalAt(6, 3), "Earlier")
        };

        var events = TimelineBuilder.Build(Friday, Zone, Sources(entries: entries));

        Assert.Equal(["Earlier", "Later"], events.Select(item => item.Why));
    }

    // Local time in November 2026, in the home's zone. Stockholm is one hour ahead of UTC then.
    static DateTimeOffset LocalAt(int day, int hour, int minute = 0)
    {
        return new DateTimeOffset(2026, 11, day, hour, minute, 0, TimeSpan.FromHours(1));
    }

    static TimelineSources Sources(
        List<LogEntry>? entries = null,
        List<GoalCheck>? checks = null,
        List<RuleRun>? runs = null,
        DayReview? review = null,
        List<DeviceSwitch>? switches = null,
        List<Instruction>? instructions = null)
    {
        var known = instructions ?? [new Instruction { Id = "abc12345", Summary = "Floor heat on at 06:30." }];
        var names = new Dictionary<string, string?> { ["switch.water_heater"] = "Water heater" };
        return new TimelineSources(entries ?? [], checks ?? [], runs ?? [], switches ?? [], known, review, names, [], []);
    }

    static LogEntry Log(
        string kind,
        DateTimeOffset time,
        string message,
        string? service = null,
        string? entityId = "switch.water_heater")
    {
        return new LogEntry
        {
            TimeUtc = time,
            Kind = kind,
            InstructionId = "abc12345",
            EntityId = entityId,
            Service = service,
            Message = message
        };
    }

    static GoalCheck Check(DateTimeOffset deadline, bool met, decimal ranHours)
    {
        return new GoalCheck
        {
            InstructionId = "abc12345",
            EntityId = "switch.water_heater",
            DeadlineUtc = deadline,
            Met = met,
            NeededHours = 2m,
            RanHours = ranHours
        };
    }

    static RuleRun Run(DateTimeOffset fired, List<RuleRunAction> actions)
    {
        return new RuleRun { InstructionId = "abc12345", FiredUtc = fired, Actions = actions };
    }

    static RuleRunAction Action(string service, bool? followed, string? entityId = "switch.water_heater", string? actual = null)
    {
        return new RuleRunAction { Service = service, EntityId = entityId, Followed = followed, Actual = actual };
    }

    static DayReview Review(DateOnly day, DateTimeOffset createdUtc)
    {
        return new DayReview
        {
            Day = day,
            Score = "1 of 1 goals met · no problems",
            CreatedUtc = createdUtc
        };
    }
}
