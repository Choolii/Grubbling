using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Grubbling.Mcp;

// The Reviews, Inventory and Storage pages as MCP tools. Each tool calls the page's own API (see McpApi), so it reads and
// checks exactly what the page does. A tool that changes something runs through McpChanges: only a client with the right may,
// and it is written on the timeline. The answer is the page's JSON as it is.
[McpServerToolType]
public sealed class McpUpkeepTools
{
    // Reads
    [McpServerTool(Name = "get_reviews", ReadOnly = true)]
    [Description("Returns the daily reviews, newest first, and the week summaries. The latest review is get_latest_review.")]
    public static Task<string> GetReviewsAsync(
        McpApi api,
        [Description("How many of the last days to return, from 1 to 14. Left out returns the full window.")] int? days = null,
        CancellationToken cancellationToken = default)
    {
        var path = days is null ? "api/reviews" : $"api/reviews?days={days}";
        return api.GetAsync(path, cancellationToken);
    }

    [McpServerTool(Name = "get_storage_summary", ReadOnly = true)]
    [Description("Returns the Storage tab's summary: the disk, the writes per day, InfluxDB, and the daily trend of the disk's use.")]
    public static Task<string> GetStorageSummaryAsync(McpApi api, CancellationToken cancellationToken = default)
    {
        return api.GetAsync("api/storage/summary", cancellationToken);
    }

    [McpServerTool(Name = "get_attention", ReadOnly = true)]
    [Description("Returns what needs the user's attention, as the Home tab shows it: questions waiting for an answer, and calls and expected outcomes that failed in the last day and are not marked seen.")]
    public static Task<string> GetAttentionAsync(McpApi api, CancellationToken cancellationToken = default)
    {
        return api.GetAsync("api/attention", cancellationToken);
    }

    [McpServerTool(Name = "get_inventory", ReadOnly = true)]
    [Description("Returns the inventory run: its questions, its groups of devices with the proposed changes, and whether the AI is ready.")]
    public static Task<string> GetInventoryAsync(McpApi api, CancellationToken cancellationToken = default)
    {
        return api.GetAsync("api/inventory", cancellationToken);
    }

    [McpServerTool(Name = "get_storage_entities", ReadOnly = true)]
    [Description("Returns every entity in Home Assistant with its state, area, device and how often it writes to the recorder and to InfluxDB, for the storage review.")]
    public static Task<string> GetStorageEntitiesAsync(McpApi api, CancellationToken cancellationToken = default)
    {
        return api.GetAsync("api/storage/entities", cancellationToken);
    }

    // Changes: reviews

    [McpServerTool(Name = "run_review", ReadOnly = false)]
    [Description("Makes or remakes the daily review of one of the last 14 days, the same as Make it now on the Reviews page. It replaces that day's review. Needs the client's right to change Grubbling.")]
    public static Task<string> RunReviewAsync(
        McpApi api,
        McpChanges changes,
        [Description("The day to review, as yyyy-MM-dd, such as 2026-11-09. It must be one of the 14 days before today.")] string day,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Made the review of {day}",
            () => api.PostAsync($"api/reviews/run?day={Uri.EscapeDataString(day)}", null, cancellationToken),
            cancellationToken);
    }

    // Changes: inventory

    [McpServerTool(Name = "start_inventory", ReadOnly = false)]
    [Description("Starts a new inventory run, the same as Start on the Inventory page. Needs the client's right to change Grubbling.")]
    public static Task<string> StartInventoryAsync(McpApi api, McpChanges changes, CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Started the inventory",
            () => api.PostAsync("api/inventory/start", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "answer_inventory", ReadOnly = false)]
    [Description("Answers the inventory's question in plain words, the same as Send on the Inventory page. Answers are at most 1000 characters. Needs the client's right to change Grubbling.")]
    public static Task<string> AnswerInventoryAsync(
        McpApi api,
        McpChanges changes,
        [Description("The answer to the question that get_inventory shows, in plain words.")] string text,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Answered the inventory question",
            () => api.PostAsync("api/inventory/answer", new { text }, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "approve_inventory_group", ReadOnly = false)]
    [Description("Approves one group of proposed changes in the inventory, so they reach the devices. Needs the client's right to change Grubbling.")]
    public static Task<string> ApproveInventoryGroupAsync(
        McpApi api,
        McpChanges changes,
        [Description("The group's index, from get_inventory.")] int index,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Approved inventory group {index}",
            () => api.PostAsync($"api/inventory/groups/{index}/approve", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "dismiss_inventory_group", ReadOnly = false)]
    [Description("Dismisses one group of proposed changes in the inventory, so nothing reaches the devices from it. Needs the client's right to change Grubbling.")]
    public static Task<string> DismissInventoryGroupAsync(
        McpApi api,
        McpChanges changes,
        [Description("The group's index, from get_inventory.")] int index,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Dismissed inventory group {index}",
            () => api.PostAsync($"api/inventory/groups/{index}/dismiss", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "approve_all_inventory", ReadOnly = false)]
    [Description("Approves every group of proposed changes in the inventory, the same as Approve all on the Inventory page. Needs the client's right to change Grubbling.")]
    public static Task<string> ApproveAllInventoryAsync(McpApi api, McpChanges changes, CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Approved all inventory groups",
            () => api.PostAsync("api/inventory/approve-all", null, cancellationToken),
            cancellationToken);
    }

    // Changes: attention and storage

    [McpServerTool(Name = "mark_attention_seen", ReadOnly = false)]
    [Description("Marks the problems on the Needs attention card as seen, the same as Mark as seen on the Home tab. The questions stay until answered. Needs the client's right to change Grubbling.")]
    public static Task<string> MarkAttentionSeenAsync(McpApi api, McpChanges changes, CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Marked the problems as seen",
            () => api.PostAsync("api/attention/seen", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "purge_storage_history", ReadOnly = false, Destructive = true)]
    [Description("Asks for approval to clear an entity's old history from the recorder, the same as Clear history on the Storage tab. Nothing is cleared until the user approves; then it cannot be got back. Needs the client's right to change Grubbling.")]
    public static Task<string> PurgeStorageHistoryAsync(
        McpApi api,
        McpChanges changes,
        [Description("The entity id, from get_storage_entities.")] string entity_id,
        [Description("How many of the last days of history to keep.")] int keep_days,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Asked to clear the history of {entity_id}",
            () => api.PostAsync("api/storage/purge", new { entityId = entity_id, keepDays = keep_days }, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "disable_storage_entity", ReadOnly = false, Destructive = true)]
    [Description("Asks for approval to disable an entity that writes too much to the recorder, the same as Disable on the storage review. The entity is disabled only after the user approves. Needs the client's right to change Grubbling.")]
    public static Task<string> DisableStorageEntityAsync(
        McpApi api,
        McpChanges changes,
        [Description("The entity id to disable, from get_storage_entities.")] string entity_id,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Asked to disable {entity_id}",
            () => api.PostAsync("api/storage/disable", new { entityId = entity_id }, cancellationToken),
            cancellationToken);
    }
}
