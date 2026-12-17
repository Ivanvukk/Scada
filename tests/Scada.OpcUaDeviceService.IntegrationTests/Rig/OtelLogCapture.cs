using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>One log record as the service's OpenTelemetry pipeline exports it, with the resource attributes of its provider.</summary>
internal sealed record ExportedLogRecord(string Category, string Message, IReadOnlyDictionary<string, object?> Resource);

/// <summary>
/// Exporter the test adds beside the service's OTLP exporter. It records what the service exports, so a test can check the
/// resource attributes every exported record carries.
/// </summary>
internal sealed class OtelLogCapture : BaseExporter<LogRecord>
{
    private readonly ConcurrentQueue<ExportedLogRecord> _records = new();

    /// <summary>Every exported record so far.</summary>
    public IReadOnlyList<ExportedLogRecord> Records => _records.ToArray();

    /// <summary>Adds this exporter to the host's OpenTelemetry logger provider.</summary>
    public void AddTo(WebApplicationBuilder builder)
        => builder.Services.ConfigureOpenTelemetryLoggerProvider(logging => logging.AddProcessor(new SimpleLogRecordExportProcessor(this)));

    /// <inheritdoc />
    public override ExportResult Export(in Batch<LogRecord> batch)
    {
        var resource = new Dictionary<string, object?>();
        foreach (var (key, value) in ParentProvider.GetResource().Attributes)
        {
            resource[key] = value;
        }

        foreach (var record in batch)
        {
            _records.Enqueue(new ExportedLogRecord(record.CategoryName ?? string.Empty, record.FormattedMessage ?? record.Body ?? string.Empty, resource));
        }

        return ExportResult.Success;
    }
}
