using System.Collections.Concurrent;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.Messaging;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Device state boundary fake: records every reported state in order.
/// </summary>
internal sealed class FakeDeviceStatePublisher : IDeviceStatePublisher
{
    public ConcurrentQueue<DeviceState> Reported { get; } = new();

    public ConcurrentQueue<bool> OutdatedReports { get; } = new();

    public bool ConfigurationOutdated => OutdatedReports.LastOrDefault();

    public void Report(DeviceState state) => Reported.Enqueue(state);

    public void ReportConfigurationOutdated(bool outdated) => OutdatedReports.Enqueue(outdated);
}
