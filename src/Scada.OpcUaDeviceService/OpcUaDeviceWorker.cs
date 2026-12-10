using System.Threading.Channels;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService;

/// <summary>
/// Runs the device as a state machine: loads and checks the configuration, connects to the OPC UA server,
/// reacts to configuration changes and start and stop commands, and retries after failures.
/// The loop never ends before the host stops.
/// </summary>
public sealed class OpcUaDeviceWorker(
    IDeviceConfigurationProvider configurationProvider,
    OpcUaUserIdentityFactory identityFactory,
    TagValuePipeline pipeline,
    Func<IOpcUaConnection> connectionFactory,
    Channel<DeviceCommand> commands,
    TimeProvider timeProvider,
    ILogger<OpcUaDeviceWorker> logger) : BackgroundService
{
    // SDS-OPC-184 — Retry delay starts at 5000 ms
    internal static readonly TimeSpan InitialRetryDelay = TimeSpan.FromMilliseconds(5000);

    // SDS-OPC-163, SDS-OPC-164 — Bad confirmation wait of at most 1000 ms
    internal static readonly TimeSpan BadConfirmationTimeout = TimeSpan.FromMilliseconds(1000);

    private readonly Lock _stateLock = new();
    // SDS-OPC-123 — Initial state Stopped
    private DeviceState _state = DeviceState.Stopped;
    private TimeSpan _retryDelay = InitialRetryDelay;
    // SDS-OPC-36 — Stop override held in memory since process start
    private bool _stopOverride;
    // SDS-OPC-212 — Active tags of the last checked configuration, empty before one
    private IReadOnlyList<Tag> _activeTags = [];
    private Device? _device;
    private OpcUaSettings? _settings;
    private long _connectionEndedAt;

    private enum Step
    {
        Load,
        LoadFailed,
        Misconfigured,
        Idle,
        Connect,
        RetryConnect
    }

    /// <summary>
    /// Current device state.
    /// </summary>
    public DeviceState State
    {
        get
        {
            lock (_stateLock)
            {
                return _state;
            }
        }
    }

    /// <inheritdoc />
    // SDS-OPC-135 — Loop catches everything except shutdown cancellation
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var step = Step.Load;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                step = step switch
                {
                    Step.Load => await LoadAsync(stoppingToken),
                    Step.LoadFailed => await WaitAfterLoadFailureAsync(stoppingToken),
                    Step.Misconfigured => await WaitWhileMisconfiguredAsync(stoppingToken),
                    Step.Idle => await WaitWhileIdleAsync(stoppingToken),
                    Step.Connect => await RunConnectionAsync(stoppingToken),
                    _ => await WaitBeforeRetryAsync(stoppingToken)
                };
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Device {DeviceName} worker step {Step} failed, reloading after the retry delay", _device?.Name, step);
                step = Step.LoadFailed;
            }
        }
    }

    // SDS-OPC-01, SDS-OPC-211, SDS-OPC-233 — Load, check, and choose the next step
    private async Task<Step> LoadAsync(CancellationToken cancellationToken)
    {
        DeviceConfiguration configuration;
        try
        {
            configuration = await configurationProvider.GetConfigurationAsync(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Loading the configuration of device {DeviceName} failed", _device?.Name);
            // SDS-OPC-211 — Faulted before the retry delay
            SetState(DeviceState.Faulted);
            return Step.LoadFailed;
        }

        var device = configuration.Device;
        _device = device;
        // SDS-OPC-233 — Device name for the overflow Warnings
        pipeline.DeviceName = device.Name;
        // SDS-OPC-184, SDS-OPC-257 — Retry delay takes a positive reconnect period
        if (device.ReconnectPeriod > 0)
        {
            _retryDelay = TimeSpan.FromMilliseconds(device.ReconnectPeriod);
        }

        var settings = await CheckConfigurationAsync(device, cancellationToken);
        if (settings is null)
        {
            return Step.Misconfigured;
        }

        _settings = settings;
        // SDS-OPC-07, SDS-OPC-212 — Keep the active tags of the checked configuration
        _activeTags = ActiveTags(configuration.Tags);

        // SDS-OPC-06, SDS-OPC-36 — No connection while disabled or stop-overridden
        if (!device.IsEnabled || _stopOverride)
        {
            logger.LogInformation("Device {DeviceName} is not started, enabled {IsEnabled}, stop command {StopOverride}",
                device.Name, device.IsEnabled, _stopOverride);
            // SDS-OPC-210 — Leave Misconfigured to Stopped
            if (State == DeviceState.Misconfigured)
            {
                SetState(DeviceState.Stopped);
            }

            return Step.Idle;
        }

        // SDS-OPC-209 — Valid enabled configuration starts a connection attempt
        return Step.Connect;
    }

    // SDS-OPC-214 — Only the worker sets Misconfigured, in the checks
    private async Task<OpcUaSettings?> CheckConfigurationAsync(Device device, CancellationToken cancellationToken)
    {
        // SDS-OPC-05, SDS-OPC-204 — Wrong device type is Misconfigured
        if (device.DeviceType != DeviceType.OpcUa)
        {
            logger.LogError("Device {DeviceName} is of type {DeviceType}, this service runs only OpcUa devices", device.Name, device.DeviceType);
            SetState(DeviceState.Misconfigured);
            return null;
        }

        var errors = OpcUaDeviceValidator.Validate(device, out var settings);
        if (errors.Count > 0 || settings is null)
        {
            // SDS-OPC-14 — One Error entry per validation error
            foreach (var error in errors)
            {
                logger.LogError("Device {DeviceName} has an invalid configuration: {ValidationError}", device.Name, error);
            }

            // SDS-OPC-203 — Misconfigured after logging the errors
            SetState(DeviceState.Misconfigured);
            return null;
        }

        try
        {
            // SDS-OPC-205 — Credential check after validation
            await identityFactory.CheckCredentialAsync(device, cancellationToken);
        }
        catch (CredentialException ex)
        {
            logger.LogError(ex, "Device {DeviceName} has no usable credential", device.Name);
            // SDS-OPC-206 — Credential error is Misconfigured
            SetState(DeviceState.Misconfigured);
            return null;
        }

        return settings;
    }

    // SDS-OPC-07 — Only enabled Input or Output tags
    private static List<Tag> ActiveTags(IReadOnlyList<Tag> tags)
    {
        var active = new List<Tag>(tags.Count);
        foreach (var tag in tags)
        {
            if (tag.IsEnabled && tag.TagType is TagType.Input or TagType.Output)
            {
                active.Add(tag);
            }
        }

        return active;
    }

    // SDS-OPC-133 — Wait the retry delay after a load failure
    private async Task<Step> WaitAfterLoadFailureAsync(CancellationToken cancellationToken)
    {
        var deadline = timeProvider.GetUtcNow() + _retryDelay;
        while (true)
        {
            switch (await NextCommandAsync(deadline - timeProvider.GetUtcNow(), null, cancellationToken))
            {
                case null:
                case DeviceCommand.DeviceConfig:
                case DeviceCommand.TagConfig:
                    return Step.Load;
                case DeviceCommand.Stop:
                    // SDS-OPC-36 — Stop override
                    _stopOverride = true;
                    break;
            }
        }
    }

    // SDS-OPC-134, SDS-OPC-207, SDS-OPC-208 — No connection, reload after delay or config command
    private async Task<Step> WaitWhileMisconfiguredAsync(CancellationToken cancellationToken)
    {
        var deadline = timeProvider.GetUtcNow() + _retryDelay;
        while (true)
        {
            switch (await NextCommandAsync(deadline - timeProvider.GetUtcNow(), null, cancellationToken))
            {
                case null:
                case DeviceCommand.DeviceConfig:
                case DeviceCommand.TagConfig:
                    return Step.Load;
                case DeviceCommand.Start:
                    // SDS-OPC-207 — A start command creates no connection
                    logger.LogInformation("Start command for device {DeviceName} ignored while Misconfigured", _device?.Name);
                    break;
                case DeviceCommand.Stop:
                    // SDS-OPC-36 — Stop override
                    _stopOverride = true;
                    break;
            }
        }
    }

    // SDS-OPC-06 — Wait on the command channel without a connection
    private async Task<Step> WaitWhileIdleAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            switch (await NextCommandAsync(null, null, cancellationToken))
            {
                case DeviceCommand.DeviceConfig:
                case DeviceCommand.TagConfig:
                    return Step.Load;
                case DeviceCommand.Start when _device is { IsEnabled: false } device:
                    // SDS-OPC-200, SDS-OPC-201 — Ignore start of a disabled device with a Warning
                    OpcUaLog.StartIgnoredDisabled(logger, device.Name);
                    break;
                case DeviceCommand.Start:
                    // SDS-OPC-34 — Start override starts a connection attempt
                    _stopOverride = false;
                    return Step.Connect;
                case DeviceCommand.Stop:
                    _stopOverride = true;
                    break;
            }
        }
    }

    // SDS-OPC-41 — Wait the reconnect period minus time since the end
    private async Task<Step> WaitBeforeRetryAsync(CancellationToken cancellationToken)
    {
        var period = TimeSpan.FromMilliseconds(_device!.ReconnectPeriod);
        while (true)
        {
            var remaining = period - timeProvider.GetElapsedTime(_connectionEndedAt);
            switch (await NextCommandAsync(remaining, null, cancellationToken))
            {
                case null:
                    return Step.Connect;
                case DeviceCommand.DeviceConfig:
                case DeviceCommand.TagConfig:
                    return Step.Load;
                case DeviceCommand.Start:
                    // SDS-OPC-34 — Start override starts a connection attempt now
                    _stopOverride = false;
                    return Step.Connect;
                case DeviceCommand.Stop:
                    // SDS-OPC-36 — No attempt while stop-overridden
                    _stopOverride = true;
                    return Step.Idle;
            }
        }
    }

    // SDS-OPC-41, SDS-OPC-127 — One connection from attempt to end
    private async Task<Step> RunConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = connectionFactory();
        connection.StateChanged += OnConnectionStateChanged;
        try
        {
            return await DriveConnectionAsync(connection, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // SDS-OPC-43, SDS-OPC-164 — Bad, then close the session on shutdown
            await PublishBadThenCloseAsync(connection);
            throw;
        }
        finally
        {
            connection.StateChanged -= OnConnectionStateChanged;
            // SDS-OPC-41, SDS-OPC-179 — Dispose before the retry wait
            await connection.DisposeAsync();
        }
    }

    private async Task<Step> DriveConnectionAsync(IOpcUaConnection connection, CancellationToken cancellationToken)
    {
        var device = _device!;
        var tagConfigPending = false;
        using (var connectCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            var connect = ConnectAsync(connection, device, connectCancellation.Token);
            while (await NextCommandAsync(null, connect, cancellationToken) is { } command)
            {
                switch (command)
                {
                    case DeviceCommand.DeviceConfig:
                        await CancelConnectAsync(connectCancellation, connect);
                        // SDS-OPC-31 — Close, then reload without delay
                        await connection.CloseAsync(CancellationToken.None);
                        return Step.Load;
                    case DeviceCommand.Stop:
                        await CancelConnectAsync(connectCancellation, connect);
                        return await StopAsync(connection);
                    case DeviceCommand.TagConfig:
                        tagConfigPending = true;
                        break;
                    case DeviceCommand.Start:
                        _stopOverride = false;
                        break;
                }
            }

            try
            {
                await connect;
            }
            catch (CredentialException ex)
            {
                logger.LogError(ex, "Device {DeviceName} has no usable credential", device.Name);
                // SDS-OPC-206 — Credential error is Misconfigured, not the failure path
                SetState(DeviceState.Misconfigured);
                return Step.Misconfigured;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _connectionEndedAt = timeProvider.GetTimestamp();
                LogConnectFailure(device, ex);
                // SDS-OPC-63, SDS-OPC-65, SDS-OPC-127 — Faulted after a failed connection attempt
                SetState(DeviceState.Faulted);
                return Step.RetryConnect;
            }
        }

        if (tagConfigPending)
        {
            await ApplyTagConfigurationAsync(connection, cancellationToken);
        }

        while (await NextCommandAsync(null, connection.Completion, cancellationToken) is { } command)
        {
            switch (command)
            {
                case DeviceCommand.DeviceConfig:
                    // SDS-OPC-31 — Close, then reload without delay
                    await connection.CloseAsync(CancellationToken.None);
                    return Step.Load;
                case DeviceCommand.TagConfig:
                    await ApplyTagConfigurationAsync(connection, cancellationToken);
                    break;
                case DeviceCommand.Start:
                    // SDS-OPC-34 — Start override, already connected
                    _stopOverride = false;
                    break;
                case DeviceCommand.Stop:
                    return await StopAsync(connection);
            }
        }

        // SDS-OPC-41, SDS-OPC-127 — Reconnection stopped is Faulted, then retry
        _connectionEndedAt = timeProvider.GetTimestamp();
        logger.LogError("Reconnection of device {DeviceName} stopped with {Reason}, starting a new attempt", device.Name, connection.Completion.Result);
        SetState(DeviceState.Faulted);
        return Step.RetryConnect;
    }

    private async Task ConnectAsync(IOpcUaConnection connection, Device device, CancellationToken cancellationToken)
    {
        await connection.ConnectAsync(device, _settings!, _activeTags, cancellationToken);
    }

    // SDS-OPC-64 — Server status code as structured property
    private void LogConnectFailure(Device device, Exception exception)
    {
        if (exception is ServiceResultException serviceResult)
        {
            logger.LogError(exception, "Connecting device {DeviceName} failed with {StatusCode}, retrying in {Delay} ms",
                device.Name, serviceResult.StatusCode, device.ReconnectPeriod);
            return;
        }

        logger.LogError(exception, "Connecting device {DeviceName} failed, retrying in {Delay} ms", device.Name, device.ReconnectPeriod);
    }

    private static async Task CancelConnectAsync(CancellationTokenSource connectCancellation, Task connect)
    {
        await connectCancellation.CancelAsync();
        try
        {
            await connect;
        }
        catch (Exception)
        {
            // The attempt was abandoned on purpose, its outcome no longer matters.
        }
    }

    // SDS-OPC-35, SDS-OPC-36, SDS-OPC-163 — Stop override, Bad, then close
    private async Task<Step> StopAsync(IOpcUaConnection connection)
    {
        _stopOverride = true;
        await PublishBadThenCloseAsync(connection);
        return Step.Idle;
    }

    // SDS-OPC-163, SDS-OPC-164 — Await Bad confirmation at most 1000 ms, then close
    private async Task PublishBadThenCloseAsync(IOpcUaConnection connection)
    {
        try
        {
            await pipeline.PublishAllBadAsync(_activeTags, timeProvider.GetUtcNow().UtcDateTime)
                .WaitAsync(BadConfirmationTimeout, timeProvider);
        }
        catch (TimeoutException)
        {
            logger.LogWarning("Bad values of device {DeviceName} not confirmed within {Timeout} ms, closing the session",
                _device?.Name, BadConfirmationTimeout.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Publishing Bad values of device {DeviceName} failed", _device?.Name);
        }

        await connection.CloseAsync(CancellationToken.None);
    }

    // SDS-OPC-32 — Reload and apply the new active tags without reconnecting
    private async Task ApplyTagConfigurationAsync(IOpcUaConnection connection, CancellationToken cancellationToken)
    {
        DeviceConfiguration configuration;
        try
        {
            configuration = await configurationProvider.GetConfigurationAsync(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Loading the tag configuration of device {DeviceName} failed, keeping the current tags", _device?.Name);
            return;
        }

        var tags = ActiveTags(configuration.Tags);
        try
        {
            await connection.ApplyTagsAsync(tags, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Applying the tag configuration of device {DeviceName} failed", _device?.Name);
            return;
        }

        _activeTags = tags;
    }

    /// <summary>
    /// Returns the next command, or <c>null</c> when <paramref name="timeout"/> elapses or <paramref name="other"/> completes first.
    /// </summary>
    private async Task<DeviceCommand?> NextCommandAsync(TimeSpan? timeout, Task? other, CancellationToken cancellationToken)
    {
        if (other is { IsCompleted: true } || timeout <= TimeSpan.Zero)
        {
            return null;
        }

        using var wakeUp = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            var delay = timeout is { } t ? Task.Delay(t, timeProvider, wakeUp.Token) : null;
            while (true)
            {
                if (commands.Reader.TryRead(out var command))
                {
                    return command;
                }

                var wait = commands.Reader.WaitToReadAsync(wakeUp.Token).AsTask();
                var done = (delay, other) switch
                {
                    (null, null) => await Task.WhenAny(wait),
                    (null, { } o) => await Task.WhenAny(wait, o),
                    ({ } d, null) => await Task.WhenAny(wait, d),
                    ({ } d, { } o) => await Task.WhenAny(wait, d, o)
                };
                cancellationToken.ThrowIfCancellationRequested();
                if (done != wait)
                {
                    return null;
                }
            }
        }
        finally
        {
            await wakeUp.CancelAsync();
        }
    }

    private void OnConnectionStateChanged(DeviceState state) => SetState(state);

    /// <summary>
    /// Sets the device state, logs the change, and publishes Bad values for the states that require it.
    /// </summary>
    /// <param name="state">New device state.</param>
    /// <param name="badTimestamp">Timestamp of the Bad values, or <c>null</c> for the current time.</param>
    // SDS-OPC-129 — Update under lock, side effects after releasing it
    private void SetState(DeviceState state, DateTime? badTimestamp = null)
    {
        DeviceState previous;
        lock (_stateLock)
        {
            previous = _state;
            if (previous == state)
            {
                return;
            }

            _state = state;
        }

        // SDS-OPC-130 — Log every state change at Information
        logger.LogInformation("Device state {Previous} -> {New}", previous, state);

        // SDS-OPC-161 — Bad publication without awaiting it
        if (state is DeviceState.Faulted or DeviceState.Reconnecting or DeviceState.Stopped or DeviceState.Misconfigured)
        {
            PublishAllBad(badTimestamp ?? timeProvider.GetUtcNow().UtcDateTime);
        }
    }

    // SDS-OPC-161, SDS-OPC-212 — Fire-and-forget Bad for the last checked active tags
    private void PublishAllBad(DateTime timestamp)
    {
        try
        {
            _ = pipeline.PublishAllBadAsync(_activeTags, timestamp)
                .ContinueWith(
                    static (task, state) => ((ILogger)state!).LogError(task.Exception, "Publishing Bad values failed"),
                    logger,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Publishing Bad values of device {DeviceName} failed", _device?.Name);
        }
    }
}
