using System.Diagnostics.Metrics;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Diagnostics;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Meter factory that creates plain meters, so tests can listen with a <see cref="MeterListener"/>.
/// </summary>
internal sealed class FakeMeterFactory : IMeterFactory
{
    private readonly List<Meter> _meters = [];

    /// <summary>Meters created by this factory.</summary>
    public IReadOnlyList<Meter> Meters => _meters;

    public Meter Create(MeterOptions options)
    {
        var meter = new Meter(options);
        _meters.Add(meter);
        return meter;
    }

    public void Dispose() => _meters.ForEach(m => m.Dispose());

    /// <summary>Creates metrics on a fresh meter, reporting <paramref name="state"/> or Stopped.</summary>
    public static OpcUaDeviceMetrics Metrics(Func<DeviceState>? state = null) => new FakeMeterFactory().CreateMetrics(state);

    /// <summary>Creates metrics on a meter of this factory, reporting <paramref name="state"/> or Stopped.</summary>
    public OpcUaDeviceMetrics CreateMetrics(Func<DeviceState>? state = null) => new(this, state ?? (() => DeviceState.Stopped));
}
