using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Inventory;
using Grubbling.Llm;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Grubbling.Web;
using Xunit;

namespace Grubbling.Tests.Web;

// The built-in agents as the Agents page reads them. Each test writes what a job keeps in its store, then reads the view.
public sealed class BuiltInAgentsViewTests
{
    static readonly DateTimeOffset Made = new(2026, 11, 6, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ListsTheFiveJobs_InTheOrderThePageShows()
    {
        using var rig = new BuiltInRig();

        var views = await rig.View.ListAsync();

        Assert.Equal(
            new[] { "Day plan", "Daily review", "Drafting", "Getting to know the home", "Learning price sensors" },
            views.Select(view => view.Name));
        Assert.Equal(new[] { "Plan", "Review", "Draft", "Inventory", "Learn" }, views.Select(view => view.Job));
    }

    [Fact]
    public async Task NothingRun_EveryJobSaysNotRunYet_WithNoTime()
    {
        using var rig = new BuiltInRig();

        var views = await rig.View.ListAsync();

        Assert.All(views, view => Assert.Equal("Not run yet", view.LastRunText));
        Assert.All(views, view => Assert.Null(view.LastRunUtc));
    }

    [Fact]
    public async Task ModelName_ForSameAsDrafting_IsTheDraftingModel()
    {
        using var rig = new BuiltInRig();
        var model = await rig.Providers.AddProviderWithModelAsync("Home AI", "http://ai.test/v1", "gpt-small");
        await rig.Providers.SetJobsAsync(model.Id, null);

        var views = await rig.View.ListAsync();

        var plan = views.Single(view => view.Job == "Plan");
        Assert.Null(plan.ModelId);
        Assert.Equal("Home AI · gpt-small", plan.ModelName);

        var draft = views.Single(view => view.Job == "Draft");
        Assert.Equal(model.Id, draft.ModelId);
        Assert.Equal("Home AI · gpt-small", draft.ModelName);
    }

    [Fact]
    public async Task ModelName_ForOwnPick_IsThatModel()
    {
        using var rig = new BuiltInRig();
        var small = await rig.Providers.AddProviderWithModelAsync("Home AI", "http://ai.test/v1", "gpt-small");
        var bigger = await rig.Providers.AddModelAsync(small.ProviderId, new ModelForm("gpt-big", null, null, null));
        await rig.Providers.SetJobsAsync(small.Id, bigger.Id);

        var views = await rig.View.ListAsync();

        var learn = views.Single(view => view.Job == "Learn");
        Assert.Equal(bigger.Id, learn.ModelId);
        Assert.Equal("Home AI · gpt-big", learn.ModelName);

        var draft = views.Single(view => view.Job == "Draft");
        Assert.Equal("Home AI · gpt-small", draft.ModelName);
    }

    [Fact]
    public async Task DayPlan_LastRun_IsTheTriggerTheSteps_AndWhoMadeIt()
    {
        using var rig = new BuiltInRig();
        var step = new DayPlanStep("abc12345", "light.hall", Made, Made.AddHours(1), 20m, "Cheap hour");
        var plan = new DayPlan(
            Day: new DateOnly(2026, 11, 6),
            MadeAtUtc: Made,
            Trigger: "New prices came",
            Outlook: "A cheap morning.",
            Steps: [step, step],
            Struck: [],
            Watch: [],
            FromAi: false,
            ModelName: null,
            PriceFingerprint: "prices",
            AdjustmentsKey: "abc12345:1");
        await rig.DayPlans.SaveAsync(plan);

        var views = await rig.View.ListAsync();

        var view = views.Single(item => item.Job == "Plan");
        Assert.Equal(Made, view.LastRunUtc);
        Assert.Equal("New prices came · 2 steps (fallback)", view.LastRunText);
    }

    [Fact]
    public async Task DailyReview_LastRun_IsTheScoreOfTheNewestDay()
    {
        using var rig = new BuiltInRig();
        var today = new DateOnly(2026, 11, 6);
        await rig.Reviews.SaveDayAsync(new DayReview { Day = new DateOnly(2026, 11, 5), Score = "Yesterday", CreatedUtc = Made.AddDays(-1) }, today);
        await rig.Reviews.SaveDayAsync(new DayReview { Day = today, Score = "4 of 4 goals met", CreatedUtc = Made }, today);

        var views = await rig.View.ListAsync();

        var view = views.Single(item => item.Job == "Review");
        Assert.Equal(Made, view.LastRunUtc);
        Assert.Equal("4 of 4 goals met", view.LastRunText);
    }

    [Fact]
    public async Task Drafting_LastRun_IsTheNewestDraftedInstruction_WithTheSummaryCut()
    {
        using var rig = new BuiltInRig();
        var drafted = new Instruction
        {
            Text = "Keep the hall warm",
            Summary = new string('x', 200),
            DraftedBy = "Home AI · gpt-small"
        };
        await rig.Instructions.SaveAsync(drafted);
        await rig.Instructions.SaveAsync(new Instruction { Text = "Typed by hand", Summary = "Not drafted" });

        var views = await rig.View.ListAsync();

        var view = views.Single(item => item.Job == "Draft");
        var stored = await rig.Instructions.GetAsync(drafted.Id);
        Assert.Equal(stored!.UpdatedUtc, view.LastRunUtc);
        Assert.Equal(80, view.LastRunText.Length);
        Assert.EndsWith("…", view.LastRunText);
    }

    [Fact]
    public async Task Inventory_LastRun_IsTheStatusAndCounts_AtTheFinish()
    {
        using var rig = new BuiltInRig();
        await rig.Inventory.SaveAsync(new InventoryRun
        {
            StartedUtc = Made,
            FinishedUtc = Made.AddMinutes(5),
            Status = InventoryStatus.Done,
            Groups = [new InventoryGroup { Title = "Hall" }, new InventoryGroup { Title = "Kitchen" }],
            Questions = [new EntityText(["light.hall"], "What is this?")]
        });

        var views = await rig.View.ListAsync();

        var view = views.Single(item => item.Job == "Inventory");
        Assert.Equal(Made.AddMinutes(5), view.LastRunUtc);
        Assert.Equal("Done · 2 groups · 1 question", view.LastRunText);
    }

    [Fact]
    public async Task Inventory_RunStillGoing_UsesItsStart()
    {
        using var rig = new BuiltInRig();
        await rig.Inventory.SaveAsync(new InventoryRun
        {
            StartedUtc = Made,
            Status = InventoryStatus.Running
        });

        var views = await rig.View.ListAsync();

        var view = views.Single(item => item.Job == "Inventory");
        Assert.Equal(Made, view.LastRunUtc);
        Assert.Equal("Running · 0 groups · 0 questions", view.LastRunText);
    }

    [Fact]
    public async Task Learning_LastRun_SaysWhenTheSensorWasSet_WithNoTime()
    {
        using var rig = new BuiltInRig();
        await rig.Home.SetPriceSensorAsync("sensor.nordpool");

        var views = await rig.View.ListAsync();

        var view = views.Single(item => item.Job == "Learn");
        Assert.Null(view.LastRunUtc);
        Assert.Equal("Learned when the price sensor was set.", view.LastRunText);
    }

    // The stores of one data folder, and the view over them. The folder is deleted when the rig is disposed.
    sealed class BuiltInRig : IDisposable
    {
        readonly TempDirectory folder = new();

        public BuiltInRig()
        {
            var settings = TestSettings.For(folder.Folder);
            Providers = new ProviderStore(settings);
            DayPlans = new DayPlanStore(settings);
            Reviews = new DayReviewStore(settings);
            Instructions = new InstructionStore(settings);
            Inventory = new InventoryStore(settings);
            Home = new HomeStore(settings);
            View = new BuiltInAgentsView(Providers, DayPlans, Reviews, Instructions, Inventory, Home);
        }

        public ProviderStore Providers { get; }

        public DayPlanStore DayPlans { get; }

        public DayReviewStore Reviews { get; }

        public InstructionStore Instructions { get; }

        public InventoryStore Inventory { get; }

        public HomeStore Home { get; }

        public BuiltInAgentsView View { get; }

        public void Dispose()
        {
            folder.Dispose();
        }
    }
}
