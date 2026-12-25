using Grubbling.Inventory;
using Grubbling.Llm;

namespace Grubbling.Web;

// The inventory over HTTP. Reading changes nothing. Starting, answering and approving are asked for by the user, and
// nothing reaches a device until a group is approved.
public static class InventoryEndpoints
{
    // An answer is typed by the user. A long one is cut short by the AI anyway, so the limit is kept well above a sentence.
    const int MaxAnswerLength = 1000;

    public static WebApplication MapInventoryEndpoints(this WebApplication app)
    {
        app.MapGet("/api/inventory", GetAsync);
        app.MapPost("/api/inventory/start", StartAsync);
        app.MapPost("/api/inventory/answer", AnswerAsync);
        app.MapPost("/api/inventory/groups/{index:int}/approve", ApproveAsync);
        app.MapPost("/api/inventory/groups/{index:int}/dismiss", DismissAsync);
        app.MapPost("/api/inventory/approve-all", ApproveAllAsync);

        return app;
    }

    static async Task<IResult> GetAsync(InventoryStore store, InventoryGate gate, ProviderStore providers, CancellationToken ct)
    {
        return Results.Ok(await ViewAsync(store, gate, providers, ct));
    }

    static Task<IResult> StartAsync(
        InventoryStarter starter,
        InventoryStore store,
        InventoryGate gate,
        ProviderStore providers,
        CancellationToken ct)
    {
        return RunAsync(async () =>
        {
            await starter.StartAsync(ct);
            return Results.Accepted("/api/inventory", await ViewAsync(store, gate, providers, ct));
        });
    }

    static Task<IResult> AnswerAsync(
        InventoryAnswerRequest? request,
        InventoryAnswerer answerer,
        InventoryStore store,
        InventoryGate gate,
        ProviderStore providers,
        CancellationToken ct)
    {
        var text = request?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return Task.FromResult(Results.BadRequest(new { error = "Write an answer first." }));
        }

        if (text.Length > MaxAnswerLength)
        {
            return Task.FromResult(Results.BadRequest(new { error = $"The answer is longer than {MaxAnswerLength} characters." }));
        }

        return RunAsync(async () =>
        {
            await answerer.AnswerAsync(text, ct);
            return Results.Ok(await ViewAsync(store, gate, providers, ct));
        });
    }

    static Task<IResult> ApproveAsync(
        int index,
        InventoryApprover approver,
        InventoryStore store,
        InventoryGate gate,
        ProviderStore providers,
        CancellationToken ct)
    {
        return RunAsync(async () =>
        {
            await approver.ApproveAsync(index, ct);
            return Results.Ok(await ViewAsync(store, gate, providers, ct));
        });
    }

    static Task<IResult> DismissAsync(
        int index,
        InventoryApprover approver,
        InventoryStore store,
        InventoryGate gate,
        ProviderStore providers,
        CancellationToken ct)
    {
        return RunAsync(async () =>
        {
            await approver.DismissAsync(index, ct);
            return Results.Ok(await ViewAsync(store, gate, providers, ct));
        });
    }

    static Task<IResult> ApproveAllAsync(
        InventoryApprover approver,
        InventoryStore store,
        InventoryGate gate,
        ProviderStore providers,
        CancellationToken ct)
    {
        return RunAsync(async () =>
        {
            await approver.ApproveAllAsync(ct);
            return Results.Ok(await ViewAsync(store, gate, providers, ct));
        });
    }

    static async Task<InventoryView> ViewAsync(InventoryStore store, InventoryGate gate, ProviderStore providers, CancellationToken ct)
    {
        // Asked before and after the run is read. A run that ends in between would otherwise look like one that was cut off.
        var busyBefore = gate.IsBusy;
        var run = await store.LoadAsync(ct);
        var aiReady = await providers.GetForJobAsync(AiJob.Inventory, ct) is not null;
        return InventoryView.Of(run, aiReady, busyBefore || gate.IsBusy);
    }

    // Each refusal has one status, so the page can show the reason in the card.
    static async Task<IResult> RunAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (InventoryStateException ex)
        {
            return Results.Conflict(new { error = ex.Message });
        }
        catch (NoAiProviderException ex)
        {
            return Results.Conflict(new { error = ex.Message });
        }
        catch (InventoryGroupNotFoundException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
        catch (InventorySaveException ex)
        {
            return ex.NotFound
                ? Results.NotFound(new { error = ex.Message })
                : Results.BadRequest(new { error = ex.Message });
        }
        catch (InventoryAiException ex)
        {
            return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status502BadGateway);
        }
    }
}

public sealed record InventoryAnswerRequest(string? Text);
