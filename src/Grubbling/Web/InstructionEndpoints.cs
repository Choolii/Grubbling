using Grubbling.Automations;
using Grubbling.Agents;
using Grubbling.HomeAssistant;
using Grubbling.Llm;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.Web;

public static class InstructionEndpoints
{
    public static WebApplication MapInstructionEndpoints(this WebApplication app)
    {
        app.MapGet("/api/instructions", ListAsync);
        app.MapGet("/api/instructions/{id}", GetAsync);
        app.MapGet("/api/instructions/{id}/automation", AutomationAsync);
        app.MapPost("/api/instructions", CreateAsync).AddEndpointFilter(LlmGate.RequireDraftAsync);
        app.MapPost("/api/instructions/{id}/answer", AnswerAsync).AddEndpointFilter(LlmGate.RequireDraftAsync);
        app.MapPost("/api/instructions/{id}/storage-suggestions", StorageSuggestionsAsync).AddEndpointFilter(LlmGate.RequireDraftAsync);
        app.MapPost("/api/instructions/{id}/redraft", RedraftAsync).AddEndpointFilter(LlmGate.RequireDraftAsync);
        app.MapPost("/api/instructions/{id}/merge", MergeAsync).AddEndpointFilter(LlmGate.RequireDraftAsync);
        app.MapPost("/api/instructions/{id}/activate", ActivateAsync);
        app.MapPost("/api/instructions/{id}/preview", PreviewAsync);
        app.MapPost("/api/instructions/{id}/go-live", GoLiveAsync);
        app.MapPost("/api/instructions/{id}/pause", PauseAsync);
        app.MapDelete("/api/instructions/{id}", DeleteAsync);
        app.MapPost("/api/instructions/{id}/automation/restore", RestoreAutomationAsync);
        app.MapPost("/api/instructions/{id}/automation/let-go", LetGoAutomationAsync);

        return app;
    }

    static Task<IResult> StorageSuggestionsAsync(string id, InstructionService instructions, AgentStore agents, AgentRunner runner, CancellationToken ct)
    {
        return RunAsync(ct, async () =>
        {
            var instruction = await instructions.GetAsync(id, ct);
            var agent = new Agent
            {
                Id = "storage-" + instruction.Id,
                Name = "Storage review",
                ModelId = instruction.ProviderId,
                Mission = "Review storage and suggest entities the user could disable. Read storage and home memory first. " +
                    "Use disable_entity to request approval for suitable candidates, with a specific reason for each. " +
                    "Respect the user's request and memory. Explain the findings and any unavailable data in the user's language. " +
                    "User's messages: " + string.Join("\n", instruction.Conversation.Where(message => message.Role == "user").Select(message => message.Content)),
                Scope = new AgentScope { WholeHome = true },
                Tools = ["get_storage", "get_memory", "disable_entity"],
                MaxToolCalls = 15
            };
            await agents.SaveAsync(agent, ct);
            var run = await runner.RunAsync(agent, "Storage review", false, ct);
            return Results.Ok(new { run.Status, run.Problem, run.Summary });
        });
    }

    static async Task<IResult> ListAsync(InstructionService service, GrubblingSettings settings, CancellationToken ct)
    {
        var instructions = await service.ListAsync(ct);
        return Results.Ok(instructions.Select(instruction => InstructionView.Of(instruction, settings.DryRun)));
    }

    // The page gets the view, not the stored instruction, so the stored conversation is not sent (see FollowUpLines).
    static Task<IResult> GetAsync(string id, InstructionService service, GrubblingSettings settings, CancellationToken ct)
    {
        return RunAsync(ct, async () => Results.Ok(InstructionView.Of(await service.GetAsync(id, ct), settings.DryRun)));
    }

    // The automation a rule is written as, built with the dry run setting as it is now. That is what Grubbling writes, so
    // the page shows it without a call to Home Assistant. A goal or an adjustment has no automation.
    static Task<IResult> AutomationAsync(string id, InstructionService service, GrubblingSettings settings, CancellationToken ct)
    {
        return RunAsync(ct, async () =>
        {
            var instruction = await service.GetAsync(id, ct);
            if (instruction.Rule is null)
            {
                return Results.NotFound(new { error = $"Instruction '{id}' is not a rule, so it has no automation." });
            }

            try
            {
                return Results.Ok(AutomationBuilder.Build(instruction, settings.DryRun));
            }
            catch (InvalidOperationException ex)
            {
                // A rule that was never valid, such as one with no trigger, cannot be built. The message says what is missing.
                return Results.Conflict(new { error = ex.Message });
            }
        });
    }

    // Drafting calls the AI, so these routes refuse before the handler runs when it is not set up.
    static Task<IResult> CreateAsync(CreateRequest? request, InstructionService service, CancellationToken ct)
    {
        return RunAsync(ct, async () => Results.Ok(await service.CreateAsync(request?.Text ?? string.Empty, request?.ProviderId, ct)));
    }

    static Task<IResult> AnswerAsync(string id, AnswerRequest? request, InstructionService service, CancellationToken ct)
    {
        return RunAsync(ct, async () => Results.Ok(await service.AnswerAsync(id, request?.Answer ?? string.Empty, ct)));
    }

    static Task<IResult> RedraftAsync(string id, TextRequest? request, InstructionService service, CancellationToken ct)
    {
        return RunAsync(ct, async () => Results.Ok(await service.RedraftAsync(id, request?.Text ?? string.Empty, ct)));
    }

    // Merges this instruction into the other one that changes the same device. The answer is the merged instruction.
    static Task<IResult> MergeAsync(string id, MergeRequest? request, InstructionMerger merger, GrubblingSettings settings, CancellationToken ct)
    {
        return RunAsync(ct, async () => Results.Ok(InstructionView.Of(await merger.MergeAsync(id, request?.IntoId ?? string.Empty, ct), settings.DryRun)));
    }

    static Task<IResult> ActivateAsync(string id, InstructionService service, CancellationToken ct)
    {
        return RunAsync(ct, async () => Results.Ok(await service.ActivateAsync(id, ct)));
    }

    static Task<IResult> PreviewAsync(string id, InstructionService service, GrubblingSettings settings, CancellationToken ct)
    {
        return RunAsync(ct, async () => Results.Ok(InstructionView.Of(await service.PreviewAsync(id, ct), settings.DryRun)));
    }

    static Task<IResult> GoLiveAsync(string id, InstructionService service, GrubblingSettings settings, CancellationToken ct)
    {
        return RunAsync(ct, async () => Results.Ok(InstructionView.Of(await service.GoLiveAsync(id, ct), settings.DryRun)));
    }

    static Task<IResult> PauseAsync(string id, InstructionService service, CancellationToken ct)
    {
        return RunAsync(ct, async () => Results.Ok(await service.PauseAsync(id, ct)));
    }

    static Task<IResult> RestoreAutomationAsync(string id, InstructionService service, CancellationToken ct)
    {
        return RunAsync(ct, async () => Results.Ok(await service.RestoreAutomationAsync(id, ct)));
    }

    static Task<IResult> LetGoAutomationAsync(string id, InstructionService service, CancellationToken ct)
    {
        return RunAsync(ct, async () =>
        {
            await service.LetGoAutomationAsync(id, ct);
            return Results.NoContent();
        });
    }

    static Task<IResult> DeleteAsync(string id, InstructionService service, CancellationToken ct)
    {
        return RunAsync(ct, async () =>
        {
            var deleted = await service.DeleteAsync(id, ct);
            return deleted ? Results.NoContent() : Results.NotFound(new { error = $"No instruction with id '{id}'." });
        });
    }

    // Maps the service's errors to status codes, so each handler stays one line.
    static async Task<IResult> RunAsync(CancellationToken ct, Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (InstructionNotFoundException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
        catch (InstructionStateException ex)
        {
            return Results.Conflict(new { error = ex.Message });
        }
        catch (InstructionConflictException ex)
        {
            return Results.Conflict(new { error = ex.Message });
        }
        catch (InstructionInputException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
        catch (NoAiProviderException ex)
        {
            // The drafting model went missing between the check and the draft. Same answer as the check.
            return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // The HTTP client's timeout fired, not the caller leaving. Local models are slow, so this is a real case.
            return Results.Json(
                new { error = "Home Assistant or the AI took too long to answer. Try again." },
                statusCode: StatusCodes.Status504GatewayTimeout);
        }
        catch (HttpRequestException ex)
        {
            // Home Assistant or the AI did not answer properly. Nothing was saved, so the instruction keeps its last state.
            return Results.Json(
                new { error = $"Home Assistant or the AI service failed: {ex.Message}" },
                statusCode: StatusCodes.Status502BadGateway);
        }
    }
}

public sealed record TextRequest(string? Text);

// ProviderId is the id of a model, and is optional. Without it, the drafting model drafts.
public sealed record CreateRequest(string? Text, string? ProviderId);

public sealed record AnswerRequest(string? Answer);

public sealed record MergeRequest(string? IntoId);
