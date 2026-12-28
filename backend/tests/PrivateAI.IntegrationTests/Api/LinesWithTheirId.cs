using Microsoft.Extensions.Logging;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>The application's own lines with the trace id of the scope they were written in, as the console shows them.</summary>
internal sealed class LinesWithTheirId : ILoggerProvider, ISupportExternalScope
{
    private readonly Lock _gate = new();
    private readonly List<(string? TraceId, string Message)> _lines = [];
    private IExternalScopeProvider _scopes = null!;

    public IReadOnlyList<(string? TraceId, string Message)> Lines
    {
        get
        {
            lock (_gate)
            {
                return [.. _lines];
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _lines.Clear();
        }
    }

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName.StartsWith("PrivateAI.", StringComparison.Ordinal));

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose()
    {
    }

    private void Add(string message)
    {
        string? id = null;
        _scopes.ForEachScope<object?>((scope, _) =>
        {
            if (scope is IEnumerable<KeyValuePair<string, object>> values)
            {
                id = values.FirstOrDefault(value => value.Key == "TraceId").Value as string ?? id;
            }
        }, null);
        lock (_gate)
        {
            _lines.Add((id, message));
        }
    }

    private sealed class Logger(LinesWithTheirId owner, bool isOurs) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => isOurs;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (isOurs)
            {
                owner.Add(formatter(state, exception));
            }
        }
    }
}
