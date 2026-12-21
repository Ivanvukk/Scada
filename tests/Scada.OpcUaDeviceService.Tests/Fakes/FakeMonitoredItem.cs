using Opc.Ua;
using Opc.Ua.Client.Subscriptions.MonitoredItems;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Monitored item that only carries a name, enough to build an SDK notification.
/// A non-null <paramref name="nameFailure"/> makes reading the name throw.
/// A non-null <paramref name="error"/> reports the item as not created with that error.
/// <paramref name="created"/> false reports the item as not created yet, with no error.
/// </summary>
internal sealed class FakeMonitoredItem(string name, Exception? nameFailure = null, ServiceResult? error = null, uint clientHandle = 0,
    bool created = true) : IMonitoredItem
{
    public string Name => nameFailure is null ? name : throw nameFailure;
    public uint Order => 0;
    public uint ServerId => 0;
    public bool Created => created && error is null;
    public ServiceResult Error => error ?? ServiceResult.Good;
    public MonitoringFilterResult FilterResult => null!;
    public MonitoringMode CurrentMonitoringMode => MonitoringMode.Reporting;
    public TimeSpan CurrentSamplingInterval => TimeSpan.Zero;
    public uint CurrentQueueSize => 1;
    public uint ClientHandle => clientHandle;
    public IEnumerable<IMonitoredItem> TriggeringItems => [];
    public IEnumerable<IMonitoredItem> TriggeredItems => [];
    public ValueTask ConditionRefreshAsync(CancellationToken ct) => ValueTask.CompletedTask;
}
