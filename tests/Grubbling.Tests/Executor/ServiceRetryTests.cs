using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Executor;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Executor;

public sealed class ServiceRetryTests
{
    static readonly DateTimeOffset NowUtc = new(2026, 11, 6, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RunAsync_MakesOneAttempt_WhenTheCallWorks()
    {
        var (retry, time) = CreateRetry();
        var calls = 0;

        var result = await retry.RunAsync(_ =>
        {
            calls++;
            return Task.CompletedTask;
        }, CancellationToken.None);

        Assert.Equal(1, result.Attempts);
        Assert.Null(result.Error);
        Assert.Equal(1, calls);
        Assert.Empty(time.Delays);
    }

    [Fact]
    public async Task RunAsync_RetriesNetworkErrors_UntilOneWorks()
    {
        var (retry, time) = CreateRetry();
        var calls = 0;

        var result = await retry.RunAsync(_ =>
        {
            calls++;
            if (calls < 3)
            {
                throw new HttpRequestException("connection refused");
            }

            return Task.CompletedTask;
        }, CancellationToken.None);

        Assert.Equal(3, result.Attempts);
        Assert.Null(result.Error);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10)], time.Delays);
    }

    [Fact]
    public async Task RunAsync_RetriesTimeouts()
    {
        var (retry, _) = CreateRetry();
        var calls = 0;

        var result = await retry.RunAsync(_ =>
        {
            calls++;
            if (calls == 1)
            {
                // HttpClient reports its own timeout as a TaskCanceledException, with no cancellation requested.
                throw new TaskCanceledException("The request timed out.");
            }

            return Task.CompletedTask;
        }, CancellationToken.None);

        Assert.Equal(2, result.Attempts);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task RunAsync_RetriesAnAttemptThatHangsPastTheAttemptTimeout()
    {
        var (retry, _) = CreateRetry(attemptTimeout: TimeSpan.FromMilliseconds(20));
        var calls = 0;

        var result = await retry.RunAsync(async token =>
        {
            calls++;
            if (calls < ServiceRetry.MaxAttempts)
            {
                // Waits until the attempt's own timeout cancels it, the way a stuck socket would hold a call.
                await Task.Delay(Timeout.Infinite, token);
            }
        }, CancellationToken.None);

        Assert.Equal(ServiceRetry.MaxAttempts, calls);
        Assert.Null(result.Error);
    }

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task RunAsync_RetriesTemporaryStatuses(HttpStatusCode status)
    {
        var (retry, _) = CreateRetry();
        var calls = 0;

        var result = await retry.RunAsync(_ =>
        {
            calls++;
            throw new HttpRequestException("busy", null, status);
        }, CancellationToken.None);

        Assert.Equal(ServiceRetry.MaxAttempts, calls);
        Assert.Equal(ServiceRetry.MaxAttempts, result.Attempts);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task RunAsync_DoesNotRetry_OtherClientErrors(HttpStatusCode status)
    {
        // The request itself is wrong, so sending it again would fail the same way.
        var (retry, time) = CreateRetry();
        var calls = 0;

        var result = await retry.RunAsync(_ =>
        {
            calls++;
            throw new HttpRequestException("refused", null, status);
        }, CancellationToken.None);

        Assert.Equal(1, calls);
        Assert.Equal(1, result.Attempts);
        Assert.IsType<HttpRequestException>(result.Error);
        Assert.Empty(time.Delays);
    }

    [Fact]
    public async Task RunAsync_GivesUpAfterThreeAttempts_AndReturnsTheLastError()
    {
        var (retry, time) = CreateRetry();
        var calls = 0;

        var result = await retry.RunAsync(_ =>
        {
            calls++;
            throw new HttpRequestException($"failure {calls}");
        }, CancellationToken.None);

        Assert.Equal(ServiceRetry.MaxAttempts, calls);
        Assert.Equal(3, result.Attempts);
        Assert.Equal("failure 3", result.Error!.Message);
        Assert.Equal(2, time.Delays.Count);
    }

    [Fact]
    public async Task RunAsync_DoesNotRetry_OtherErrors()
    {
        var (retry, time) = CreateRetry();
        var calls = 0;

        var result = await retry.RunAsync(_ =>
        {
            calls++;
            throw new InvalidOperationException("Home Assistant URL is not set.");
        }, CancellationToken.None);

        // Waiting will not fix a bug, so the first error is final.
        Assert.Equal(1, calls);
        Assert.Equal(1, result.Attempts);
        Assert.IsType<InvalidOperationException>(result.Error);
        Assert.Empty(time.Delays);
    }

    [Fact]
    public async Task RunAsync_Throws_WhenTheCallerCancels()
    {
        var (retry, time) = CreateRetry();
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => retry.RunAsync(_ =>
        {
            cancellation.Cancel();
            throw new TaskCanceledException("stopped");
        }, cancellation.Token));

        Assert.Empty(time.Delays);
    }

    static (ServiceRetry Retry, ManualTimeProvider Time) CreateRetry(TimeSpan? attemptTimeout = null)
    {
        var time = new ManualTimeProvider(NowUtc);
        var retry = new ServiceRetry(time, NullLogger<ServiceRetry>.Instance)
        {
            AttemptTimeout = attemptTimeout ?? TimeSpan.FromSeconds(15)
        };

        return (retry, time);
    }
}
