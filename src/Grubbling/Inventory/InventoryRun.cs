using Grubbling.HomeModel;
using Grubbling.Llm;

namespace Grubbling.Inventory;

// The newest inventory run, as inventory.json keeps it. A run reads the home, asks the AI, and then waits for the user to
// approve or dismiss its groups. Answers to the questions change the groups, and approved groups stay as they are.
public sealed class InventoryRun
{
    public DateTimeOffset StartedUtc { get; set; }

    public DateTimeOffset? FinishedUtc { get; set; }

    // One of InventoryStatus.
    public string Status { get; set; } = InventoryStatus.Running;

    // Why the run failed, in plain words. Empty when it did not.
    public string Problem { get; set; } = string.Empty;

    public string? Model { get; set; }

    // Only while the run is going: where it is now.
    public InventoryProgress? Progress { get; set; }

    // What the run read. It is kept so an answer can be given with the same facts.
    public InventoryFacts? Facts { get; set; }

    public List<InventoryGroup> Groups { get; set; } = [];

    public List<EntityText> Concerns { get; set; } = [];

    public List<EntityText> Questions { get; set; } = [];

    public List<InventoryAnswer> Answers { get; set; } = [];
}

public static class InventoryStatus
{
    public const string Running = "running";

    public const string Done = "done";

    public const string Failed = "failed";
}

// Where a running run is. Looking reads the home. Asking sends one call to the AI, the Call-th of Calls.
public sealed class InventoryProgress
{
    public string Stage { get; set; } = InventoryStage.Looking;

    public int Entities { get; set; }

    public int Call { get; set; }

    public int Calls { get; set; }
}

public static class InventoryStage
{
    public const string Looking = "looking";

    public const string Asking = "asking";
}

// A group the user can approve. Its name, area and use line come from the home, not from the AI.
public sealed class InventoryGroup
{
    public string Title { get; set; } = string.Empty;

    public string? Area { get; set; }

    public string? Use { get; set; }

    public string MainEntityId { get; set; } = string.Empty;

    public List<GroupEntity> Entities { get; set; } = [];

    public InventorySuggestion Suggestion { get; set; } = new();

    public string Reason { get; set; } = string.Empty;

    public bool Approved { get; set; }

    public bool Dismissed { get; set; }
}

public sealed record GroupEntity(string EntityId, string Name);

// A concern or a question, with the entities it is about.
public sealed record EntityText(List<string> EntityIds, string Text);

public sealed record InventoryAnswer(string Text, DateTimeOffset AtUtc);

// The name of the model that made an inventory answer, such as "Home AI · llama3". The page shows it, so it names both.
public static class InventoryModelName
{
    public static string Of(ResolvedModel model)
    {
        return $"{model.ProviderName} · {model.Model}";
    }
}

