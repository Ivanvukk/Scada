using System.Reflection;
using Microsoft.Extensions.Options;
using Opc.Ua.Client.Subscriptions;
using Opc.Ua.Client.Subscriptions.MonitoredItems;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Subscription boundary fake: records the options of every monitored item added, and accepts every add.
/// Any other member throws, so a test notices an unexpected SDK call.
/// </summary>
internal sealed class RecordingSubscription
{
    private readonly List<(string Name, MonitoredItemOptions Options)> _added = [];

    public RecordingSubscription()
    {
        var collection = DispatchProxy.Create<IMonitoredItemCollection, Proxy>();
        ((Proxy)(object)collection).Handler = OnCollectionCall;
        var subscription = DispatchProxy.Create<ISubscription, Proxy>();
        ((Proxy)(object)subscription).Handler = (method, _) => method.Name == "get_MonitoredItems"
            ? collection
            : throw new NotSupportedException(method.Name);
        Subscription = subscription;
    }

    public ISubscription Subscription { get; }

    public IReadOnlyList<(string Name, MonitoredItemOptions Options)> Added => _added;

    private object? OnCollectionCall(MethodInfo method, object?[] args)
    {
        if (method.Name != nameof(IMonitoredItemCollection.TryAdd) || args.Length != 3)
        {
            throw new NotSupportedException(method.Name);
        }

        var name = (string)args[0]!;
        _added.Add((name, ((IOptionsMonitor<MonitoredItemOptions>)args[1]!).CurrentValue));
        args[2] = new FakeMonitoredItem(name);
        return true;
    }

    /// <summary>Forwards every interface call to <see cref="Handler"/>.</summary>
    public class Proxy : DispatchProxy
    {
        public Func<MethodInfo, object?[], object?> Handler { get; set; } = (method, _) => throw new NotSupportedException(method.Name);

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args ?? []);
    }
}
