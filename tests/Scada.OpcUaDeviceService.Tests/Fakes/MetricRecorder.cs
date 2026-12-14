using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Records every measurement of the meters of one <see cref="FakeMeterFactory"/>.
/// </summary>
internal sealed class MetricRecorder : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly SemaphoreSlim _recorded = new(0);

    public MetricRecorder(FakeMeterFactory factory)
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (factory.Meters.Contains(instrument.Meter))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<int>((instrument, value, _, _) => Record(instrument.Name, value));
        _listener.SetMeasurementEventCallback<long>((instrument, value, _, _) => Record(instrument.Name, value));
        _listener.SetMeasurementEventCallback<double>((instrument, value, _, _) => Record(instrument.Name, value));
        _listener.Start();
    }

    public ConcurrentQueue<(string Name, double Value)> Measurements { get; } = new();

    public IEnumerable<double> Values(string name) => Measurements.Where(m => m.Name == name).Select(m => m.Value);

    public void ObserveGauges() => _listener.RecordObservableInstruments();

    /// <summary>Waits, without polling, until <paramref name="condition"/> holds after a measurement. Fails after 5 s.</summary>
    public async Task WaitUntilAsync(Func<bool> condition)
    {
        while (!condition())
        {
            Assert.True(await _recorded.WaitAsync(TimeSpan.FromSeconds(5)), "Condition not reached within 5 s.");
        }
    }

    private void Record(string name, double value)
    {
        Measurements.Enqueue((name, value));
        _recorded.Release();
    }

    public void Dispose()
    {
        _listener.Dispose();
        _recorded.Dispose();
    }
}
