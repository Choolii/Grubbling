using Microsoft.Extensions.Logging;

namespace Grubbling.Executor;

// Runs one unit of work and logs its error, so the loop that called it can carry on with the next item.
// Cancellation is not an error, so it is not caught: it still stops the caller.
public static class SafeRun
{
    // Returns the error, or null when the work finished. The error is logged at the given level with the message.
    public static async Task<Exception?> RunAsync(
        Func<Task> work,
        ILogger logger,
        LogLevel level,
        CancellationToken ct,
        string message,
        params object?[] args)
    {
        try
        {
            await work();
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.Log(level, ex, message, args);
            return ex;
        }
    }
}
