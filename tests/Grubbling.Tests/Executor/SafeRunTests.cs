using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Executor;
using Xunit;

namespace Grubbling.Tests.Executor;

public sealed class SafeRunTests
{
    [Fact]
    public async Task RunAsync_ReturnsNull_WhenTheWorkFinishes()
    {
        var ran = false;

        var error = await SafeRun.RunAsync(() =>
        {
            ran = true;
            return Task.CompletedTask;
        }, NullLogger.Instance, LogLevel.Error, CancellationToken.None, "unused {Id}", 1);

        Assert.True(ran);
        Assert.Null(error);
    }

    [Fact]
    public async Task RunAsync_ReturnsTheError_AndDoesNotStopTheCaller()
    {
        var error = await SafeRun.RunAsync(() => throw new InvalidOperationException("broken rule"),
            NullLogger.Instance, LogLevel.Error, CancellationToken.None, "Rule {Id} failed.", "abc");

        Assert.IsType<InvalidOperationException>(error);
        Assert.Equal("broken rule", error.Message);
    }

    [Fact]
    public async Task RunAsync_Rethrows_WhenTheCallerCancels()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SafeRun.RunAsync(
            () => Task.FromCanceled(cancellation.Token),
            NullLogger.Instance, LogLevel.Error, cancellation.Token, "unused"));
    }
}
