using System.Reflection;
using Microsoft.Extensions.Options;
using Opc.Ua;
using Opc.Ua.Client.Subscriptions;
using Opc.Ua.Client.Subscriptions.MonitoredItems;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Subscription boundary fake: records the options of every monitored item added, keeps the items by name,
/// and accepts every add unless <see cref="Refuse"/> is set.
/// Any other member throws, so a test notices an unexpected SDK call.
/// </summary>
internal sealed class RecordingSubscription
{
    private readonly List<(string Name, MonitoredItemOptions Options)> _added = [];
    private readonly Dictionary<string, IMonitoredItem> _items = [];
    private readonly List<uint> _removed = [];
    private uint _nextClientHandle = 1;

    public RecordingSubscription()
    {
        var collection = DispatchProxy.Create<IMonitoredItemCollection, Proxy>();
        ((Proxy)(object)collection).Handler = OnCollectionCall;
        Items = collection;
        var subscription = DispatchProxy.Create<ISubscription, Proxy>();
        ((Proxy)(object)subscription).Handler = (method, _) => method.Name switch
        {
            "get_MonitoredItems" => collection,
            "get_CurrentKeepAliveCount" => CurrentKeepAliveCount,
            "get_CurrentPublishingInterval" => CurrentPublishingInterval,
            _ => throw new NotSupportedException(method.Name)
        };
        Subscription = subscription;
    }

    public ISubscription Subscription { get; }

    /// <summary>Monitored item collection of <see cref="Subscription"/>.</summary>
    public IMonitoredItemCollection Items { get; }

    public IReadOnlyList<(string Name, MonitoredItemOptions Options)> Added => _added;

    /// <summary>Names of the monitored items currently in the subscription.</summary>
    public IReadOnlyCollection<string> Names => _items.Keys;

    /// <summary>Client handles passed to <c>TryRemove</c>, in order.</summary>
    public IReadOnlyList<uint> Removed => _removed;

    /// <summary>When true, every add is refused as <c>TryAdd</c> returning false.</summary>
    public bool Refuse { get; set; }

    /// <summary>Revised keep-alive count reported by the subscription.</summary>
    public uint CurrentKeepAliveCount { get; set; } = 2;

    /// <summary>Revised publishing interval reported by the subscription.</summary>
    public TimeSpan CurrentPublishingInterval { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Marks the item <paramref name="name"/> as not created by the server with <paramref name="statusCode"/>.</summary>
    public void Reject(string name, StatusCode statusCode)
    {
        var item = _items[name];
        _items[name] = new FakeMonitoredItem(name, error: new ServiceResult(statusCode), clientHandle: item.ClientHandle);
    }

    private object? OnCollectionCall(MethodInfo method, object?[] args)
    {
        switch (method.Name)
        {
            case nameof(IMonitoredItemCollection.TryAdd) when args.Length == 3:
                {
                    var name = (string)args[0]!;
                    if (Refuse)
                    {
                        return false;
                    }

                    _added.Add((name, ((IOptionsMonitor<MonitoredItemOptions>)args[1]!).CurrentValue));
                    var item = new FakeMonitoredItem(name, clientHandle: _nextClientHandle++);
                    _items[name] = item;
                    args[2] = item;
                    return true;
                }
            case nameof(IMonitoredItemCollection.TryGetMonitoredItemByName):
                {
                    var found = _items.TryGetValue((string)args[0]!, out var item);
                    args[1] = item;
                    return found;
                }
            case nameof(IMonitoredItemCollection.TryRemove):
                {
                    var clientHandle = (uint)args[0]!;
                    _removed.Add(clientHandle);
                    var entry = _items.FirstOrDefault(kv => kv.Value.ClientHandle == clientHandle);
                    return entry.Key is not null && _items.Remove(entry.Key);
                }
            case "get_Items":
                return _items.Values.ToArray();
            default:
                throw new NotSupportedException(method.Name);
        }
    }

    /// <summary>Forwards every interface call to <see cref="Handler"/>.</summary>
    public class Proxy : DispatchProxy
    {
        public Func<MethodInfo, object?[], object?> Handler { get; set; } = (method, _) => throw new NotSupportedException(method.Name);

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args ?? []);
    }
}
