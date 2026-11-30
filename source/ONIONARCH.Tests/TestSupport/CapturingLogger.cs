using Microsoft.Extensions.Logging;

namespace ONIONARCH.Tests.TestSupport;

/// <summary>
/// An <see cref="ILogger{TCategoryName}"/> that records every entry it is asked to write, so tests can
/// assert on what was logged (level, rendered message, exception, and any active scope state).
/// </summary>
/// <typeparam name="T">The logger category type.</typeparam>
/// <param name="minimumLevel">The lowest level reported as enabled.</param>
internal sealed class CapturingLogger<T>(LogLevel minimumLevel = LogLevel.Trace) : ILogger<T>
{
    /// <summary>The scope states currently pushed, innermost last.</summary>
    private readonly AsyncLocal<ImmutableScopeStack?> scopes = new();

    /// <summary>The entries written so far, in order. Guarded by locking on itself.</summary>
    private readonly List<LogEntry> entries = [];

    /// <summary>Gets a snapshot of the entries written so far.</summary>
    public IReadOnlyList<LogEntry> Entries
    {
        get
        {
            lock (entries)
            {
                return [.. entries];
            }
        }
    }

    /// <inheritdoc />
    public IDisposable BeginScope<TState>(TState state) where TState : notnull
    {
        var parent = scopes.Value;
        scopes.Value = new ImmutableScopeStack(state, parent);
        return new ScopeHandle(() => scopes.Value = parent);
    }

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => logLevel >= minimumLevel;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        var activeScopes = new List<object>();
        for (var scope = scopes.Value; scope is not null; scope = scope.Parent)
        {
            activeScopes.Insert(0, scope.State);
        }

        lock (entries)
        {
            entries.Add(new LogEntry(logLevel, formatter(state, exception), exception, activeScopes));
        }
    }

    /// <summary>A single captured log entry.</summary>
    /// <param name="Level">The entry's log level.</param>
    /// <param name="Message">The rendered message.</param>
    /// <param name="Exception">The exception logged with the entry, if any.</param>
    /// <param name="Scopes">The scope states active when the entry was written, outermost first.</param>
    internal sealed record LogEntry(LogLevel Level, string Message, Exception? Exception, IReadOnlyList<object> Scopes);

    /// <summary>One link in the immutable stack of active scopes.</summary>
    /// <param name="State">The scope state.</param>
    /// <param name="Parent">The enclosing scope, if any.</param>
    private sealed record ImmutableScopeStack(object State, ImmutableScopeStack? Parent);

    /// <summary>Pops a scope when disposed.</summary>
    /// <param name="onDispose">Restores the enclosing scope.</param>
    private sealed class ScopeHandle(Action onDispose) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => onDispose();
    }
}
