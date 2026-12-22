using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Inventory;
using Grubbling.Llm;
using Grubbling.Reviews;
using Grubbling.Rules;

namespace Grubbling.Web;

// The five AI jobs as built-in agents, for the Agents page. Each one says what it does, when it runs, which model it uses
// now, and when it last ran. Everything is read from the stores. Nothing here calls Home Assistant or the AI.
// LastRunUtc is null when the job has not run, or when its store keeps no time for it. LastRunText is always set.
public sealed record BuiltInAgentView(
    string Job,
    string Name,
    string What,
    string When,
    string? ModelId,
    string? ModelName,
    DateTimeOffset? LastRunUtc,
    string LastRunText,
    string Link);

public sealed class BuiltInAgentsView(
    ProviderStore providers,
    DayPlanStore dayPlans,
    DayReviewStore reviews,
    InstructionStore instructions,
    InventoryStore inventory,
    HomeStore home)
{
    const int SummaryLength = 80;

    const string NotRunYet = "Not run yet";
    const string LearnedText = "Learned when the price sensor was set.";
    const string NoScore = "No score";
    const string NoSummary = "No summary";

    // The jobs in the order the page lists them. The links go to the page that shows what each one did.
    static readonly BuiltInJob[] Jobs =
    [
        new(AiJob.Plan, "Day plan", "Plans when to adjust devices, from today's and tomorrow's prices.",
            "When new prices come, at midnight, and when something it watches happens", "#instructions"),
        new(AiJob.Review, "Daily review", "Reads each day's review and writes a short note with suggestions.",
            "Every night after 01:00", "#instructions"),
        new(AiJob.Draft, "Drafting", "Drafts new instructions, and answers the follow-up questions.",
            "When you write or answer an instruction", "#instructions"),
        new(AiJob.Inventory, "Getting to know the home", "Goes through the home's devices and asks about them.",
            "When you start it under Get to know the home", "#settings/inventory"),
        new(AiJob.Learn, "Learning price sensors", "Learns a price sensor, and learns it again when it changes.",
            "When you pick a price sensor, and when its readings change shape", "#settings/price")
    ];

    public async Task<List<BuiltInAgentView>> ListAsync(CancellationToken ct = default)
    {
        var data = await providers.LoadAsync(ct);
        var views = new List<BuiltInAgentView>();
        foreach (var job in Jobs)
        {
            views.Add(await ViewOfAsync(job, data, ct));
        }

        return views;
    }

    async Task<BuiltInAgentView> ViewOfAsync(BuiltInJob job, ProviderData data, CancellationToken ct)
    {
        var model = await providers.GetForJobAsync(job.Job, ct);
        var lastRun = await LastRunAsync(job.Job, ct);

        return new BuiltInAgentView(
            Job: job.Job.ToString(),
            Name: job.Name,
            What: job.What,
            When: job.When,
            ModelId: OwnPick(data.Jobs, job.Job),
            ModelName: model is null ? null : $"{model.ProviderName} · {model.Model}",
            LastRunUtc: lastRun.Utc,
            LastRunText: lastRun.Text,
            Link: job.Link);
    }

    // The job's own pick. Null means "same as drafting", which is how the page shows the four jobs that may have a model of their own.
    static string? OwnPick(AiJobs jobs, AiJob job)
    {
        return job switch
        {
            AiJob.Draft => jobs.DraftModelId,
            AiJob.Learn => jobs.LearnModelId,
            AiJob.Review => jobs.ReviewModelId,
            AiJob.Plan => jobs.PlanModelId,
            AiJob.Inventory => jobs.InventoryModelId,
            _ => throw new ArgumentOutOfRangeException(nameof(job), job, "Not one of the AI jobs.")
        };
    }

    async Task<LastRun> LastRunAsync(AiJob job, CancellationToken ct)
    {
        return job switch
        {
            AiJob.Plan => await PlanRunAsync(ct),
            AiJob.Review => await ReviewRunAsync(ct),
            AiJob.Draft => await DraftRunAsync(ct),
            AiJob.Inventory => await InventoryRunAsync(ct),
            AiJob.Learn => await LearnRunAsync(ct),
            _ => throw new ArgumentOutOfRangeException(nameof(job), job, "Not one of the AI jobs.")
        };
    }

    async Task<LastRun> PlanRunAsync(CancellationToken ct)
    {
        var plan = await dayPlans.LoadAsync(ct);
        if (plan is null)
        {
            return LastRun.Never;
        }

        var maker = plan.FromAi ? "(AI)" : "(fallback)";
        return new LastRun(plan.MadeAtUtc, $"{plan.Trigger} · {Count(plan.Steps.Count, "step", "steps")} {maker}");
    }

    async Task<LastRun> ReviewRunAsync(CancellationToken ct)
    {
        var data = await reviews.LoadAsync(ct);
        var newest = data.Days.MaxBy(day => day.Day);
        if (newest is null)
        {
            return LastRun.Never;
        }

        return new LastRun(newest.CreatedUtc, string.IsNullOrWhiteSpace(newest.Score) ? NoScore : newest.Score);
    }

    // Only instructions that an AI drafted count. The newest is picked by when it was last saved, which is the time shown.
    async Task<LastRun> DraftRunAsync(CancellationToken ct)
    {
        var drafted = (await instructions.ListAsync(ct))
            .Where(instruction => instruction.DraftedBy is not null)
            .MaxBy(instruction => instruction.UpdatedUtc);

        if (drafted is null)
        {
            return LastRun.Never;
        }

        return new LastRun(drafted.UpdatedUtc, ShortSummary(drafted.Summary));
    }

    async Task<LastRun> InventoryRunAsync(CancellationToken ct)
    {
        var run = await inventory.LoadAsync(ct);
        if (run is null)
        {
            return LastRun.Never;
        }

        var text = $"{StatusWord(run.Status)} · {Count(run.Groups.Count, "group", "groups")} · {Count(run.Questions.Count, "question", "questions")}";
        return new LastRun(run.FinishedUtc ?? run.StartedUtc, text);
    }

    // A learned recipe keeps no time of its own, so only the text is shown. A sensor that was never set has never been learned.
    async Task<LastRun> LearnRunAsync(CancellationToken ct)
    {
        var stored = await home.LoadAsync(ct);
        if (stored.PriceSensorEntityId is null)
        {
            return LastRun.Never;
        }

        return new LastRun(null, LearnedText);
    }

    // The summary cut to 80 characters. A cut one ends with an ellipsis, so the page shows that the text goes on.
    static string ShortSummary(string? summary)
    {
        var text = summary?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return NoSummary;
        }

        if (text.Length <= SummaryLength)
        {
            return text;
        }

        return text[..(SummaryLength - 1)] + "…";
    }

    static string StatusWord(string status)
    {
        return status switch
        {
            InventoryStatus.Running => "Running",
            InventoryStatus.Done => "Done",
            InventoryStatus.Failed => "Failed",
            _ => status
        };
    }

    static string Count(int count, string one, string many)
    {
        return count == 1 ? $"1 {one}" : $"{count} {many}";
    }

    sealed record BuiltInJob(AiJob Job, string Name, string What, string When, string Link);

    sealed record LastRun(DateTimeOffset? Utc, string Text)
    {
        public static LastRun Never { get; } = new(null, NotRunYet);
    }
}
