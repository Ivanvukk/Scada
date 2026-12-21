namespace Scada.OpcUaDeviceService.Diagnostics;

/// <summary>
/// Logger provider that writes nothing and counts every entry at Error or higher in <see cref="OpcUaDeviceMetrics"/>.
/// </summary>
/// <param name="metrics">Metrics that hold the error counter.</param>
// SDS-OPC-151 — Error log entries feed scada.opcua.errors
public sealed class ErrorCountingLoggerProvider(OpcUaDeviceMetrics metrics) : ILoggerProvider
{
    private readonly ErrorCountingLogger _logger = new(metrics);

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => _logger;

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class ErrorCountingLogger(OpcUaDeviceMetrics metrics) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error && logLevel != LogLevel.None;

        // SDS-OPC-151 — Increment once per entry at Error or higher
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                metrics.Error();
            }
        }
    }
}
