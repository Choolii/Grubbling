using Grubbling.Inventory;

namespace Grubbling.Web;

// The inventory as the page reads it. The facts are left out: the AI reads them, and the page does not need them. The groups
// come sorted by InventoryFocus, each once, so the page only draws them.
// State is "never" before any run, otherwise one of the InventoryStatus values.
public sealed record InventoryView(
    string State,
    bool AiReady,
    DateTimeOffset? StartedUtc,
    DateTimeOffset? FinishedUtc,
    string Problem,
    string? Model,
    InventoryProgress? Progress,
    int EntityCount,
    int NoiseTotal,
    List<NoiseCount> Noise,
    List<string> Outages,
    List<GroupItem> Focus,
    List<GroupItem> Rest,
    List<GroupItem> Decided,
    int GroupCount,
    int OpenCount,
    List<EntityText> Concerns,
    List<EntityText> Questions,
    List<InventoryAnswer> Answers)
{
    public const string Never = "never";

    // A run that is still marked running, when nothing is running it, was cut off by a stop of the app.
    public static InventoryView Of(InventoryRun? run, bool aiReady, bool busy)
    {
        if (run is null)
        {
            return new InventoryView(Never, aiReady, null, null, string.Empty, null, null, 0, 0, [], [], [], [], [], 0, 0, [], [], []);
        }

        var state = run.Status == InventoryStatus.Running && !busy ? InventoryStatus.Failed : run.Status;
        var problem = state == InventoryStatus.Failed && run.Problem.Length == 0 ? InventoryStore.StoppedText : run.Problem;
        var noise = run.Facts?.Noise ?? [];
        var outages = run.Facts?.Outages ?? [];
        var groups = InventoryFocus.Split(run.Groups, run.Questions, run.Concerns);

        return new InventoryView(
            State: state,
            AiReady: aiReady,
            StartedUtc: run.StartedUtc,
            FinishedUtc: run.FinishedUtc,
            Problem: problem,
            Model: run.Model,
            Progress: state == InventoryStatus.Running ? run.Progress : null,
            EntityCount: run.Facts?.EntityCount ?? 0,
            NoiseTotal: noise.Sum(item => item.Count),
            Noise: noise,
            Outages: outages.Select(outage => outage.Text).ToList(),
            Focus: groups.Focus,
            Rest: groups.Rest,
            Decided: groups.Decided,
            GroupCount: run.Groups.Count,
            OpenCount: groups.Focus.Count + groups.Rest.Count,
            Concerns: run.Concerns,
            Questions: run.Questions,
            Answers: run.Answers);
    }
}

