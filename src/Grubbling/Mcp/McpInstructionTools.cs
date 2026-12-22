using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Grubbling.Mcp;

// The Instructions page as MCP tools. Each tool calls the page's own API (see McpApi), so it reads and checks exactly what
// the page does. A tool that changes something runs through McpChanges: only a client with the right may, and it is
// written on the timeline. The answer is the page's JSON as it is.
[McpServerToolType]
public sealed class McpInstructionTools
{
    [McpServerTool(Name = "get_instruction", ReadOnly = true)]
    [Description("Returns one instruction with everything the Instructions page shows: its text, status, the drafted rule, goal or adjustment with its limits and guard sensors, questions and problems.")]
    public static Task<string> GetInstructionAsync(
        McpApi api,
        [Description("The instruction id, from list_instructions.")] string id,
        CancellationToken cancellationToken)
    {
        return api.GetAsync(InstructionPath(id), cancellationToken);
    }

    [McpServerTool(Name = "get_instruction_automation", ReadOnly = true)]
    [Description("Returns the automation a rule is written as, the same as the Automation view on the Instructions page. A goal or an adjustment has none.")]
    public static Task<string> GetInstructionAutomationAsync(
        McpApi api,
        [Description("The instruction id, from list_instructions.")] string id,
        CancellationToken cancellationToken)
    {
        return api.GetAsync($"{InstructionPath(id)}/automation", cancellationToken);
    }

    [McpServerTool(Name = "get_instruction_lessons", ReadOnly = true)]
    [Description("Returns the lessons an adjustment has learned, newest first, as the page lists them. An adjustment with none gets an empty list.")]
    public static Task<string> GetInstructionLessonsAsync(
        McpApi api,
        [Description("The instruction id, from list_instructions.")] string id,
        CancellationToken cancellationToken)
    {
        return api.GetAsync($"{InstructionPath(id)}/lessons", cancellationToken);
    }

    [McpServerTool(Name = "get_checks", ReadOnly = true)]
    [Description("Returns the checks of one goal, newest first, as the page lists them. Needs the instruction id.")]
    public static Task<string> GetChecksAsync(
        McpApi api,
        [Description("The goal's instruction id, from list_instructions.")] string instructionId,
        [Description("How many checks to return, from 1 to the page's maximum. Leave out for the page's default.")] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        return api.GetAsync(WithQuery("api/checks", ("instructionId", instructionId), ("limit", limit?.ToString())), cancellationToken);
    }

    [McpServerTool(Name = "get_goal_plans", ReadOnly = true)]
    [Description("Returns the latest plan of each goal, with its actions, the same as the plans on the Instructions page.")]
    public static Task<string> GetGoalPlansAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/goals/plans", cancellationToken);
    }

    [McpServerTool(Name = "get_plan", ReadOnly = true)]
    [Description("Returns the planned actions Grubbling has queued to run, as the page lists them.")]
    public static Task<string> GetPlanAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/plan", cancellationToken);
    }

    [McpServerTool(Name = "get_overrides", ReadOnly = true)]
    [Description("Returns the manual overrides that are active now. Grubbling backs off from these devices until they are cleared.")]
    public static Task<string> GetOverridesAsync(McpApi api, CancellationToken cancellationToken)
    {
        return api.GetAsync("api/overrides", cancellationToken);
    }

    [McpServerTool(Name = "get_log", ReadOnly = true)]
    [Description("Returns the newest entries of the log, the same as the log on the Instructions page. Each entry has a time, a kind and a reason.")]
    public static Task<string> GetLogAsync(
        McpApi api,
        [Description("How many entries to return, from 1 to the page's maximum. Leave out for the page's default.")] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        return api.GetAsync(WithQuery("api/log", ("limit", limit?.ToString())), cancellationToken);
    }

    [McpServerTool(Name = "get_rule_runs", ReadOnly = true)]
    [Description("Returns the recent runs of rules, newest first. Give an instruction id to see one rule, or leave it out for every rule.")]
    public static Task<string> GetRuleRunsAsync(
        McpApi api,
        [Description("The rule's instruction id, from list_instructions. Leave out for every rule.")] string? instructionId = null,
        [Description("How many runs to return, from 1 to the page's maximum. Leave out for the page's default.")] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        return api.GetAsync(WithQuery("api/rule-runs", ("instructionId", instructionId), ("limit", limit?.ToString())), cancellationToken);
    }

    // It writes to Home Assistant for a moment, so it needs the right to change, like the other writes.
    [McpServerTool(Name = "check_automation_access", ReadOnly = false)]
    [Description("Checks that Grubbling's token may manage automations in Home Assistant. It writes a harmless check automation, reads it back and removes it, and returns the failed step if any. Needs the client's right to change Grubbling.")]
    public static Task<string> CheckAutomationAccessAsync(McpApi api, McpChanges changes, CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            "Checked the access to Home Assistant's automations",
            () => api.PostAsync("api/automations/access-check", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "create_instruction", ReadOnly = false)]
    [Description("Creates an instruction from text, the same as typing it on the Instructions page. The AI drafts it, and may ask questions. Needs the client's right to change Grubbling.")]
    public static Task<string> CreateInstructionAsync(
        McpApi api,
        McpChanges changes,
        [Description("What the home should do, in plain words.")] string text,
        [Description("The id of the AI model to draft with, from the AI settings. Leave out for the default drafting model.")] string? providerId = null,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Created an instruction",
            () => api.PostAsync("api/instructions", new { text, providerId }, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "answer_instruction", ReadOnly = false)]
    [Description("Answers the questions Grubbling asked about an instruction, and drafts it again with the answer. Needs the client's right to change Grubbling.")]
    public static Task<string> AnswerInstructionAsync(
        McpApi api,
        McpChanges changes,
        [Description("The instruction id, from list_instructions.")] string id,
        [Description("The answer to the questions, in plain words.")] string answer,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Answered instruction {id}",
            () => api.PostAsync($"{InstructionPath(id)}/answer", new { answer }, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "activate_instruction", ReadOnly = false)]
    [Description("Switches on a ready or paused instruction, the same as Activate on the Instructions page. Needs the client's right to change Grubbling.")]
    public static Task<string> ActivateInstructionAsync(
        McpApi api,
        McpChanges changes,
        [Description("The instruction id, from list_instructions.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Activated instruction {id}",
            () => api.PostAsync($"{InstructionPath(id)}/activate", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "pause_instruction", ReadOnly = false)]
    [Description("Pauses an active instruction, the same as Pause on the Instructions page. Needs the client's right to change Grubbling.")]
    public static Task<string> PauseInstructionAsync(
        McpApi api,
        McpChanges changes,
        [Description("The instruction id, from list_instructions.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Paused instruction {id}",
            () => api.PostAsync($"{InstructionPath(id)}/pause", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "redraft_instruction", ReadOnly = false)]
    [Description("Replaces the text of an instruction and drafts it again, the same as Redraft on the Instructions page. Needs the client's right to change Grubbling.")]
    public static Task<string> RedraftInstructionAsync(
        McpApi api,
        McpChanges changes,
        [Description("The instruction id, from list_instructions.")] string id,
        [Description("The new text of the instruction, in plain words.")] string text,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Redrafted instruction {id}",
            () => api.PostAsync($"{InstructionPath(id)}/redraft", new { text }, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "merge_instruction", ReadOnly = false, Destructive = true)]
    [Description("Merges an instruction into another that changes the same device, the same as Merge on the Instructions page: both texts are drafted as one into the other instruction, which is left paused or ready, and this one is deleted. Get the other's id from sameDevice in get_instruction. Needs the client's right to change Grubbling.")]
    public static Task<string> MergeInstructionAsync(
        McpApi api,
        McpChanges changes,
        [Description("The instruction to merge and delete, from list_instructions.")] string id,
        [Description("The instruction it is merged into, which keeps its id.")] string intoId,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Merged instruction {id} into {intoId}",
            () => api.PostAsync($"{InstructionPath(id)}/merge", new { intoId }, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "delete_instruction_lesson", ReadOnly = false, Destructive = true)]
    [Description("Deletes one lesson an adjustment has learned, the same as Delete on a lesson on the Instructions page. It cannot be undone. Needs the client's right to change Grubbling.")]
    public static Task<string> DeleteInstructionLessonAsync(
        McpApi api,
        McpChanges changes,
        [Description("The instruction id, from list_instructions.")] string id,
        [Description("The lesson id, from get_instruction_lessons.")] string lessonId,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Deleted lesson {lessonId} of instruction {id}",
            () => api.DeleteAsync($"{InstructionPath(id)}/lessons/{Uri.EscapeDataString(lessonId)}", cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "let_go_instruction_automation", ReadOnly = false, Destructive = true)]
    [Description("Lets go of an instruction's automation: Home Assistant keeps the automation, Grubbling stops managing it and the instruction is removed. It cannot be undone. Needs the client's right to change Grubbling.")]
    public static Task<string> LetGoInstructionAutomationAsync(
        McpApi api,
        McpChanges changes,
        [Description("The instruction id, from list_instructions.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Let go of the automation of instruction {id}",
            () => api.PostAsync($"{InstructionPath(id)}/automation/let-go", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "restore_instruction_automation", ReadOnly = false)]
    [Description("Writes the automation of an active instruction again in Home Assistant, after it was changed by hand. Needs the client's right to change Grubbling.")]
    public static Task<string> RestoreInstructionAutomationAsync(
        McpApi api,
        McpChanges changes,
        [Description("The instruction id, from list_instructions.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Restored the automation of instruction {id}",
            () => api.PostAsync($"{InstructionPath(id)}/automation/restore", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "suggest_storage_cleanup", ReadOnly = false)]
    [Description("Runs a storage review for an instruction. The AI suggests entities to disable, and each suggestion waits for approval. Needs the client's right to change Grubbling.")]
    public static Task<string> SuggestStorageCleanupAsync(
        McpApi api,
        McpChanges changes,
        [Description("The instruction id, from list_instructions.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Ran a storage review for instruction {id}",
            () => api.PostAsync($"{InstructionPath(id)}/storage-suggestions", null, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "clear_override", ReadOnly = false, Destructive = true)]
    [Description("Clears the manual override of a device, so Grubbling takes the device back, the same as clearing it on the Instructions page. Needs the client's right to change Grubbling.")]
    public static Task<string> ClearOverrideAsync(
        McpApi api,
        McpChanges changes,
        [Description("The device's entity id, such as switch.floor_heat, from get_overrides.")] string entityId,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Cleared the override of {entityId}",
            () => api.DeleteAsync($"api/overrides/{Uri.EscapeDataString(entityId)}", cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "delete_instruction", ReadOnly = false, Destructive = true)]
    [Description("Deletes an instruction, the same as Delete on the Instructions page. It cannot be undone. Needs the client's right to change Grubbling.")]
    public static Task<string> DeleteInstructionAsync(
        McpApi api,
        McpChanges changes,
        [Description("The instruction id, from list_instructions.")] string id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Deleted instruction {id}",
            () => api.DeleteAsync(InstructionPath(id), cancellationToken),
            cancellationToken);
    }

    // The page's path for one instruction. The id is escaped, so it cannot change the path.
    static string InstructionPath(string id)
    {
        return $"api/instructions/{Uri.EscapeDataString(id)}";
    }

    // The path with its query. A value that is not given is left out, so the page uses its own default.
    static string WithQuery(string path, params (string Name, string? Value)[] values)
    {
        var parts = values
            .Where(value => !string.IsNullOrWhiteSpace(value.Value))
            .Select(value => $"{value.Name}={Uri.EscapeDataString(value.Value!)}")
            .ToList();

        return parts.Count == 0 ? path : $"{path}?{string.Join("&", parts)}";
    }
}
