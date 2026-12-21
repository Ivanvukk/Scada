using System.Diagnostics.Metrics;
using Scada.Domain.Devices;

namespace Scada.OpcUaDeviceService.Diagnostics;

/// <summary>
/// OpenTelemetry instruments of the service, on meter <see cref="MeterName"/>.
/// </summary>
// SDS-OPC-147, SDS-OPC-280 — Meter Scada.OpcUaDeviceService with the summary instruments
public sealed class OpcUaDeviceMetrics
{
    /// <summary>
    /// Name of the service meter.
    /// </summary>
    public const string MeterName = "Scada.OpcUaDeviceService";

    /// <summary>
    /// Name of the device state gauge.
    /// </summary>
    public const string DeviceStateName = "scada.opcua.device.state";

    /// <summary>
    /// Name of the published values counter.
    /// </summary>
    public const string ValuesPublishedName = "scada.opcua.values.published";

    /// <summary>
    /// Name of the publish latency histogram.
    /// </summary>
    public const string PublishLatencyName = "scada.opcua.publish.latency";

    /// <summary>
    /// Name of the error counter.
    /// </summary>
    public const string ErrorsName = "scada.opcua.errors";

    private readonly Counter<long> _valuesPublished;
    private readonly Histogram<double> _publishLatency;
    private readonly Counter<long> _errors;

    /// <summary>
    /// Creates the meter and its instruments.
    /// </summary>
    /// <param name="meterFactory">Factory that owns the meter.</param>
    /// <param name="deviceState">Returns the current device state when the gauge is observed.</param>
    public OpcUaDeviceMetrics(IMeterFactory meterFactory, Func<DeviceState> deviceState)
    {
        var meter = meterFactory.Create(MeterName);
        // SDS-OPC-148 — Device state as its integer value
        meter.CreateObservableGauge(DeviceStateName, () => (int)deviceState(), description: "Device state as integer, Misconfigured is 5");
        // SDS-OPC-149 — Confirmed value-changed messages
        _valuesPublished = meter.CreateCounter<long>(ValuesPublishedName, description: "Value-changed messages confirmed by the broker");
        // SDS-OPC-150 — Milliseconds from notification receipt to broker confirmation
        _publishLatency = meter.CreateHistogram<double>(PublishLatencyName, unit: "ms", description: "Time from notification receipt to broker confirmation");
        // SDS-OPC-151 — Log entries at Error or higher
        _errors = meter.CreateCounter<long>(ErrorsName, description: "Log entries at Error or higher");
    }

    /// <summary>
    /// Adds confirmed value-changed messages to the published counter.
    /// </summary>
    /// <param name="count">Number of messages the broker confirmed.</param>
    // SDS-OPC-149 — Count confirmed value-changed messages
    public void ValuesPublished(int count)
    {
        if (count > 0)
        {
            _valuesPublished.Add(count);
        }
    }

    /// <summary>
    /// Records the latency of one confirmed value-changed message.
    /// </summary>
    /// <param name="milliseconds">Milliseconds from notification receipt to broker confirmation.</param>
    // SDS-OPC-150 — Record one publish latency
    public void PublishLatency(double milliseconds) => _publishLatency.Record(milliseconds);

    /// <summary>
    /// Counts one log entry at Error or higher.
    /// </summary>
    // SDS-OPC-151 — Count one error entry
    public void Error() => _errors.Add(1);
}
