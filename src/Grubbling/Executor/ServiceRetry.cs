using Microsoft.Extensions.Logging;

namespace Grubbling.Executor;

// Runs one service call up to three times. Network failures and timeouts often clear up after a moment,
// such as Home Assistant restarting an integration. Any other failure would fail the same way again, so it is not retried.
public sealed class ServiceRetry(TimeProvider timeProvider, ILogger<ServiceRetry> logger)
{
    public const int MaxAttempts = 3;

    // The wait before attempt 2 and before attempt 3.
    static readonly TimeSpan[] Waits = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10)];

    // A call that hangs must not hold the executor for long. Each attempt gets this long. A timeout is retried like any other.
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(15);

    // Returns the attempt count and the last error. A null error means the call went through.
    // A cancelled request is not retried. It throws, so the caller sees that it was stopped on purpose.
    public async Task<RetryResult> RunAsync(Func<CancellationToken, Task> attempt, CancellationToken ct)
    {
        for (var number = 1; ; number++)
        {
            try
            {
                await AttemptAsync(attempt, ct);
                return new RetryResult(number, null);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                if (!IsRetryable(ex) || number == MaxAttempts)
                {
                    return new RetryResult(number, ex);
                }

                logger.LogWarning(ex, "Attempt {Attempt} of {Max} failed. Trying again.", number, MaxAttempts);
                await Task.Delay(Waits[number - 1], timeProvider, ct);
            }
        }
    }

    // The timeout is a linked token, so the caller's cancellation still wins. When only the timeout fires, the attempt
    // throws OperationCanceledException, which is retryable below.
    async Task AttemptAsync(Func<CancellationToken, Task> attempt, CancellationToken ct)
    {
        using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        attemptCts.CancelAfter(AttemptTimeout);
        await attempt(attemptCts.Token);
    }

    // A client timeout arrives as TaskCanceledException, which is an OperationCanceledException. The catch filter
    // already excludes real cancellation, so an OperationCanceledException that reaches here is a timeout.
    static bool IsRetryable(Exception ex)
    {
        return ex switch
        {
            HttpRequestException http => IsRetryableHttp(http),
            TimeoutException => true,
            OperationCanceledException => true,
            _ => false
        };
    }

    // No status means no answer at all, which is a network failure. 408 and 429 mean "try later", and 5xx means the
    // server failed. Any other 4xx means the request itself is wrong, and sending it again will not change that.
    static bool IsRetryableHttp(HttpRequestException error)
    {
        if (error.StatusCode is null)
        {
            return true;
        }

        var code = (int)error.StatusCode.Value;
        return code == 408 || code == 429 || code >= 500;
    }
}

public sealed record RetryResult(int Attempts, Exception? Error);
