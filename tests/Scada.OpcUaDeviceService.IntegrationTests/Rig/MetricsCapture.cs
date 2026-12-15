using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// One captured measurement.
/// </summary>
internal sealed record CapturedMeasurement(string Instrument, double Value, IReadOnlyDictionary<string, object?> Tags);

/// <summary>
/// In-memory metrics observer. It listens only to the meters created by one host's <see cref="IMeterFactory"/>,
/// so hosts running in parallel in the same process do not mix.
/// </summary>
internal sealed class MetricsCapture : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly ConcurrentQueue<CapturedMeasurement> _measurements = new();

    /// <summary>Starts listening to the meters named <paramref name="meterName"/> of <paramref name="meterFactory"/>.</summary>
    public MetricsCapture(IMeterFactory meterFactory, string meterName)
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == meterName && ReferenceEquals(instrument.Meter.Scope, meterFactory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<int>((i, v, t, _) => Record(i, v, t));
        _listener.SetMeasurementEventCallback<long>((i, v, t, _) => Record(i, v, t));
        _listener.SetMeasurementEventCallback<double>((i, v, t, _) => Record(i, v, t));
        _listener.Start();
    }

    /// <summary>Every measurement so far. Call <see cref="Collect"/> first to include observable instruments.</summary>
    public IReadOnlyList<CapturedMeasurement> Measurements => _measurements.ToArray();

    /// <summary>Reads every observable instrument once.</summary>
    public void Collect() => _listener.RecordObservableInstruments();

    /// <inheritdoc />
    public void Dispose() => _listener.Dispose();

    private void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var copy = new Dictionary<string, object?>(tags.Length);
        foreach (var (key, tagValue) in tags)
        {
            copy[key] = tagValue;
        }

        _measurements.Enqueue(new CapturedMeasurement(instrument.Name, value, copy));
    }
}
