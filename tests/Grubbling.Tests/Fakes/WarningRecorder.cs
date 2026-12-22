using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Grubbling.Tests.Fakes;

// Keeps every warning the app writes, with its category, so a test can count how often one was written.
public sealed class WarningRecorder : ILoggerProvider
{
    readonly ConcurrentQueue<(string Category, string Message)> written = new();

    public IEnumerable<string> MessagesFrom(string category)
    {
        return written.Where(item => item.Category == category).Select(item => item.Message).ToList();
    }

    public ILogger CreateLogger(string categoryName)
    {
        return new RecordingLogger(categoryName, written);
    }

    public void Dispose()
    {
    }

    sealed class RecordingLogger(string category, ConcurrentQueue<(string Category, string Message)> written) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel == LogLevel.Warning;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                written.Enqueue((category, formatter(state, exception)));
            }
        }
    }
}
