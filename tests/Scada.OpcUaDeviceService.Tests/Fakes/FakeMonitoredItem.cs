using Opc.Ua;
using Opc.Ua.Client.Subscriptions.MonitoredItems;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Monitored item that only carries a name, enough to build an SDK notification.
/// A non-null <paramref name="nameFailure"/> makes reading the name throw.
/// </summary>
internal sealed class FakeMonitoredItem(string name, Exception? nameFailure = null) : IMonitoredItem
{
    public string Name => nameFailure is null ? name : throw nameFailure;
    public uint Order => 0;
    public uint ServerId => 0;
    public bool Created => true;
    public ServiceResult Error => ServiceResult.Good;
    public MonitoringFilterResult FilterResult => null!;
    public MonitoringMode CurrentMonitoringMode => MonitoringMode.Reporting;
    public TimeSpan CurrentSamplingInterval => TimeSpan.Zero;
    public uint CurrentQueueSize => 1;
    public uint ClientHandle => 0;
    public IEnumerable<IMonitoredItem> TriggeringItems => [];
    public IEnumerable<IMonitoredItem> TriggeredItems => [];
    public ValueTask ConditionRefreshAsync(CancellationToken ct) => ValueTask.CompletedTask;
}
