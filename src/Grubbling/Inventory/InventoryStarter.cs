using Grubbling.Llm;

namespace Grubbling.Inventory;

// Starts an inventory run in the background, so the request answers at once and the page polls for progress. Only one job
// goes at a time, and a run needs the AI set up for the inventory job.
public sealed class InventoryStarter(
    InventoryGate gate,
    InventoryStore store,
    ProviderStore providers,
    IServiceScopeFactory scopes,
    IHostApplicationLifetime lifetime,
    TimeProvider timeProvider,
    ILogger<InventoryStarter> logger)
{
    public async Task StartAsync(CancellationToken ct)
    {
        if (!gate.TryBegin())
        {
            throw new InventoryStateException("The inventory is busy. Wait for the run to finish.");
        }

        var started = false;
        try
        {
            var model = await providers.GetForJobAsync(AiJob.Inventory, ct) ?? throw new NoAiProviderException();
            await store.SaveAsync(NewRun(model), ct);

            Launch(model);
            started = true;
        }
        finally
        {
            // The gate is held by the run from here on. Only a start that did not begin gives it back.
            if (!started)
            {
                gate.End();
            }
        }
    }

    InventoryRun NewRun(ResolvedModel model)
    {
        return new InventoryRun
        {
            StartedUtc = timeProvider.GetUtcNow(),
            Status = InventoryStatus.Running,
            Model = InventoryModelName.Of(model),
            Progress = new InventoryProgress { Stage = InventoryStage.Looking }
        };
    }

    // The run goes on after the request has answered. It gets its own scope, because the request's scope ends with the request.
    void Launch(ResolvedModel model)
    {
        var stop = lifetime.ApplicationStopping;

        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = scopes.CreateScope();
                var runner = scope.ServiceProvider.GetRequiredService<InventoryRunner>();
                await runner.RunAsync(model, stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // The app is stopping. The run keeps what it saved, and shows as stopped the next time the page is opened.
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "The inventory run could not be finished.");
            }
            finally
            {
                gate.End();
            }
        });
    }
}
