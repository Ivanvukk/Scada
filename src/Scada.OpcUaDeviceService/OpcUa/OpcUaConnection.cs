using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Client.Subscriptions;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Session to one OPC UA server with a subscription that monitors the device's tags.
/// Reconnection is handled by the SDK's <see cref="ManagedSession"/>.
/// </summary>
public sealed class OpcUaConnection(
    OpcUaApplicationFactory applicationFactory,
    ITelemetryContext telemetry,
    ITagValuePublisher publisher,
    DeadbandFilter deadbandFilter,
    ILogger<OpcUaConnection> logger) : ISubscriptionNotificationHandler, IAsyncDisposable
{
    private readonly Dictionary<string, Tag> _tagsByItemName = [];
    private ManagedSession? _session;
    private ISubscription? _subscription;

    /// <summary>
    /// Raised when the device state changes.
    /// </summary>
    public event Action<DeviceState>? StateChanged;

    /// <summary>
    /// Connects to the server and subscribes to the given tags.
    /// </summary>
    /// <param name="device">Device to connect to.</param>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <param name="identity">User identity, or <c>null</c> for anonymous access.</param>
    /// <param name="tags">Tags to monitor. <see cref="Tag.Address"/> holds the NodeId.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task ConnectAsync(Device device, OpcUaSettings settings, IUserIdentity? identity, IReadOnlyList<Tag> tags, CancellationToken cancellationToken)
    {
        StateChanged?.Invoke(DeviceState.Connecting);

        var configuration = await applicationFactory.CreateAsync(settings, cancellationToken);

        var builder = new ManagedSessionBuilder(configuration, telemetry)
            .UseEndpoint(settings.EndpointUrl, OpcUaMapper.ToMessageSecurityMode(settings.SecurityMode), null!)
            .WithSessionName($"Scada.{device.Name}")
            .WithSessionTimeout(TimeSpan.FromMilliseconds(settings.SessionTimeout))
            .WithReconnectPolicy(policy => policy with
            {
                InitialDelay = TimeSpan.FromMilliseconds(device.ReconnectPeriod),
                MaxDelay = TimeSpan.FromMilliseconds(device.ReconnectPeriod)
            });

        if (identity is not null)
        {
            builder = builder.WithUserIdentity(identity);
        }

        _session = await builder.ConnectAsync(cancellationToken);
        _session.ConnectionStateChanged += OnConnectionStateChanged;

        _subscription = _session.AddSubscription(this, options => options with
        {
            PublishingInterval = TimeSpan.FromMilliseconds(settings.PublishingInterval),
            PublishingEnabled = true
        });

        foreach (var tag in tags)
        {
            var itemName = tag.Id.ToString();
            if (_subscription.TryAddMonitoredItem(itemName, NodeId.Parse(tag.Address), options => options with
                {
                    SamplingInterval = TimeSpan.FromMilliseconds(tag.ScanRate)
                }, out _))
            {
                _tagsByItemName[itemName] = tag;
            }
            else
            {
                logger.LogWarning("Could not monitor tag {TagName} at {Address}", tag.Name, tag.Address);
            }
        }

        logger.LogInformation("Connected to {EndpointUrl}, monitoring {Count} tags", settings.EndpointUrl, _tagsByItemName.Count);
        StateChanged?.Invoke(DeviceState.Connected);
    }

    /// <inheritdoc />
    public async ValueTask OnDataChangeNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        ReadOnlyMemory<DataValueChange> notification, PublishState publishStateMask, IReadOnlyList<string> stringTable)
    {
        for (var i = 0; i < notification.Length; i++)
        {
            var change = notification.Span[i];
            if (!_tagsByItemName.TryGetValue(change.MonitoredItem?.Name ?? string.Empty, out var tag))
            {
                continue;
            }

            var dataValue = change.Value;
            var value = dataValue.WrappedValue.AsBoxedObject();
            var quality = OpcUaMapper.ToQuality(dataValue.StatusCode);

            if (!deadbandFilter.ShouldSend(tag, value, quality))
            {
                continue;
            }

            var timestamp = dataValue.SourceTimestamp.IsNull ? publishTime : dataValue.SourceTimestamp.ToDateTime();
            await publisher.PublishAsync(new TagValueChanged(tag.Id, value, quality, timestamp), CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public ValueTask OnEventDataNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        ReadOnlyMemory<EventNotification> notification, PublishState publishStateMask, IReadOnlyList<string> stringTable)
        => ValueTask.CompletedTask;

    /// <inheritdoc />
    public ValueTask OnKeepAliveNotificationAsync(ISubscription subscription, uint sequenceNumber, DateTime publishTime,
        PublishState publishStateMask)
        => ValueTask.CompletedTask;

    /// <inheritdoc />
    public ValueTask OnSubscriptionStateChangedAsync(ISubscription subscription, Opc.Ua.Client.Subscriptions.SubscriptionState newState,
        PublishState publishStateMask, CancellationToken ct)
    {
        logger.LogDebug("Subscription state changed to {State}", newState);
        return ValueTask.CompletedTask;
    }

    private void OnConnectionStateChanged(object? sender, ConnectionStateChangedEventArgs e)
    {
        logger.LogInformation("Connection state {Previous} -> {New}", e.PreviousState, e.NewState);
        if (e.NewState == ConnectionState.Connected)
        {
            // Send every value again after reconnect, so consumers get fresh quality.
            deadbandFilter.Reset();
        }

        StateChanged?.Invoke(OpcUaMapper.ToDeviceState(e.NewState));
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_session is null)
        {
            return;
        }

        _session.ConnectionStateChanged -= OnConnectionStateChanged;
        await _session.CloseAsync(CancellationToken.None);
        await _session.DisposeAsync();
        _session = null;
        _subscription = null;
        _tagsByItemName.Clear();
        StateChanged?.Invoke(DeviceState.Stopped);
    }
}
