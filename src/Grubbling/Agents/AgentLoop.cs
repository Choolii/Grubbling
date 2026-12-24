using System.Diagnostics;
using System.Text.Json;
using Grubbling.Llm;

namespace Grubbling.Agents;

// The conversation between an agent and the model. The model asks for tools, the tools answer, and this repeats until the
// model writes its summary. It stops when the model asks for nothing, when the run has used its tool calls, or when the
// run has used its time. A stop the model did not choose asks once more for the summary, with no tools, so a run always
// ends with one. A failed call ends the run as a failed run, with the steps that were taken kept.
public sealed class AgentLoop(LlmClient llm, AgentToolbox toolbox, TimeProvider timeProvider, ILogger<AgentLoop> logger)
{
    // A slow model is cut short here. The summary is asked for at once, so the run ends in time.
    public static readonly TimeSpan RunLimit = TimeSpan.FromMinutes(2);

    // A chat run gets longer. The user watches it, and can stop it.
    public static readonly TimeSpan ChatRunLimit = TimeSpan.FromMinutes(10);

    // The most of a tool's answer the AI reads. A longer answer is cut and marked, so the AI knows it is not whole.
    public const int ToolAnswerLimit = 6000;

    // A tool that was looked up answers with a whole page's data, which is longer.
    public const int LoadedToolAnswerLimit = 20000;

    // What the run log keeps of each call. The log is read by people, so it is short.
    public const int StepArgumentLimit = 1000;
    public const int StepAnswerLimit = 2000;

    // What the run log keeps of the prompt and of each thing the model wrote, so a person can read why it did what it did.
    public const int PromptLimit = 20000;
    public const int ReplyLimit = 4000;

    public const string StartMessage = "Start now. Look at what the mission needs, then write your summary.";

    public const string StopMessage = "Stop here and write your summary now.";

    // Earlier is what the agent looked up before in the same chat. It is empty for every run that is not a chat run.
    public async Task<AgentOutcome> RunAsync(
        ResolvedModel model,
        string systemPrompt,
        AgentToolContext context,
        RunTrail trail,
        IReadOnlyList<ToolChatMessage> earlier,
        TimeSpan runLimit,
        CancellationToken ct)
    {
        List<ToolChatMessage> messages = [.. earlier, ToolChatMessage.User(StartMessage)];
        trail.Prompt = AgentFormat.Cut(systemPrompt, PromptLimit);

        // The limit also cuts a call that is still waiting for the model. The clock check in ConverseAsync only sees the
        // time between calls. The summary below is asked with the caller's token, so it is not cut by the limit.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(runLimit);

        try
        {
            var finished = await ConverseAsync(model, systemPrompt, context, trail, messages, runLimit, limit.Token);
            if (finished is not null)
            {
                return finished;
            }

            return await SummaryAsync(model, systemPrompt, messages, trail, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("The AI took too long to answer in run {RunId} of agent {AgentId}.", context.RunId, context.Agent.Id);
            return AgentOutcome.Failed("The AI took too long to answer.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The AI failed in run {RunId} of agent {AgentId}.", context.RunId, context.Agent.Id);
            return AgentOutcome.Failed(ex.Message);
        }
    }

    // Asks and runs tools until the model is done. Returns its outcome, or null when a limit stopped the run first.
    async Task<AgentOutcome?> ConverseAsync(
        ResolvedModel model,
        string systemPrompt,
        AgentToolContext context,
        RunTrail trail,
        List<ToolChatMessage> messages,
        TimeSpan runLimit,
        CancellationToken limitToken)
    {
        var deadline = timeProvider.GetUtcNow() + runLimit;

        try
        {
            while (timeProvider.GetUtcNow() < deadline)
            {
                // Read again each turn, since the model may just have looked up more tools.
                var tools = toolbox.SpecsFor(context.Agent, context.LoadedTools);
                var turn = await AskAsync(model, systemPrompt, messages, tools, trail, limitToken);
                if (turn.Calls.Count == 0)
                {
                    return new AgentOutcome(AgentRunStatus.Done, turn.Content ?? string.Empty, null);
                }

                messages.Add(ToolChatMessage.Assistant(turn.Content, turn.Calls));
                await AnswerAllAsync(turn.Calls, context, trail, messages, limitToken);

                if (trail.Steps.Count >= context.Agent.MaxToolCalls)
                {
                    return null;
                }
            }
        }
        catch (OperationCanceledException) when (limitToken.IsCancellationRequested)
        {
            // The run limit fired while a call was going. The run goes on to its summary. If the caller cancelled instead,
            // the summary call is cancelled too and the exception goes on to the caller.
        }

        return null;
    }

    // One call to the model. Its tokens and what it wrote are added to the run as they come in.
    async Task<ToolTurn> AskAsync(
        ResolvedModel model,
        string systemPrompt,
        List<ToolChatMessage> messages,
        IReadOnlyList<ToolSpec> tools,
        RunTrail trail,
        CancellationToken ct)
    {
        Action<string>? onText = trail.Live is null ? null : trail.Live.AddText;
        var turn = await llm.CompleteWithToolsAsync(model, systemPrompt, messages, tools, ct, onText);
        trail.Live?.EndText(turn.Content);
        trail.AddUsage(turn.Usage);
        trail.AddReply(turn.Content, ReplyLimit);
        return turn;
    }

    // Every call gets an answer, in order, since the model expects one answer for each call it made. A call past the limit
    // is answered with a refusal and is not run.
    async Task AnswerAllAsync(
        List<ToolCall> calls,
        AgentToolContext context,
        RunTrail trail,
        List<ToolChatMessage> messages,
        CancellationToken ct)
    {
        foreach (var call in calls)
        {
            var hasRoom = trail.Steps.Count < context.Agent.MaxToolCalls && !ct.IsCancellationRequested;
            var answer = hasRoom
                ? await AnswerOneAsync(call, context, trail, ct)
                : LimitAnswer();

            messages.Add(ToolChatMessage.ToolResult(call.Id, answer));
        }
    }

    // Runs one call and keeps it as a step. The answer the AI reads is cut to ToolAnswerLimit.
    async Task<string> AnswerOneAsync(ToolCall call, AgentToolContext context, RunTrail trail, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        trail.Live?.StartStep(call.Name, call.ArgumentsJson);
        var answer = await RunToolAsync(call, context, ct);
        trail.Live?.EndStep(AgentAnswer.IsError(answer));
        var elapsed = Stopwatch.GetElapsedTime(started);

        trail.Steps.Add(new AgentStep(
            call.Name,
            AgentFormat.Cut(call.ArgumentsJson, StepArgumentLimit),
            AgentFormat.Cut(answer, StepAnswerLimit),
            (long)elapsed.TotalMilliseconds));

        var limit = context.LoadedTools.Contains(call.Name) ? LoadedToolAnswerLimit : ToolAnswerLimit;
        return AgentFormat.Cut(answer, limit);
    }

    // A tool outside the agent's list is refused, even when it exists. A tool that fails is answered as an error, so the AI can go on.
    async Task<string> RunToolAsync(ToolCall call, AgentToolContext context, CancellationToken ct)
    {
        var tool = toolbox.FindFor(context.Agent, call.Name);
        if (tool is null)
        {
            return AgentAnswer.Error($"The tool '{call.Name}' is not in this agent's toolkit.");
        }

        var arguments = ParseArguments(call.ArgumentsJson);
        if (arguments is null)
        {
            return AgentAnswer.Error("The arguments are not valid JSON.");
        }

        try
        {
            return await tool.RunAsync(arguments.Value, context, ct);
        }
        catch (Exception ex)
        {
            // Also when the run limit cut the tool short. Every call must get an answer, or the summary request is refused.
            // The next call to the model sees the cancelled token, so the run still stops.
            logger.LogWarning(ex, "The tool {Tool} failed in run {RunId}.", call.Name, context.RunId);
            return AgentAnswer.Error($"The tool failed: {ex.Message}");
        }
    }

    // The summary, asked for with no tools after a stop the model did not choose.
    async Task<AgentOutcome> SummaryAsync(
        ResolvedModel model,
        string systemPrompt,
        List<ToolChatMessage> messages,
        RunTrail trail,
        CancellationToken ct)
    {
        messages.Add(ToolChatMessage.User(StopMessage));
        var turn = await AskAsync(model, systemPrompt, messages, [], trail, ct);
        return new AgentOutcome(AgentRunStatus.Capped, turn.Content ?? string.Empty, null);
    }

    static string LimitAnswer()
    {
        return AgentAnswer.Error("This run has used its tool calls. Write your summary now.");
    }

    // The arguments the model wrote. Empty text means none. Null when the text is not JSON.
    static JsonElement? ParseArguments(string text)
    {
        var json = string.IsNullOrWhiteSpace(text) ? "{}" : text;

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            // Not an error for the run. The AI is told what was wrong, and the step shows it.
            return null;
        }
    }
}
