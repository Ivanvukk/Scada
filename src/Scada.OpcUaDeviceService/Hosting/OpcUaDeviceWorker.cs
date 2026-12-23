using System.Security.Cryptography;
using System.Threading.Channels;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.Messaging;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa.Security;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.OpcUa.Companion;
using Scada.OpcUaDeviceService.Processing;

namespace Scada.OpcUaDeviceService.Hosting;

/// <summary>
/// Runs the device as a state machine: loads and checks the configuration, connects to the OPC UA server,
/// reacts to configuration changes and start and stop commands, and retries after failures.
/// The loop never ends before the host stops.
/// </summary>
public sealed class OpcUaDeviceWorker(
    IDeviceConfigurationProvider configurationProvider,
    OpcUaUserIdentityFactory identityFactory,
    TagValuePipeline pipeline,
    IDeviceStatePublisher statePublisher,
    Func<IOpcUaConnection> connectionFactory,
    Channel<DeviceCommand> commands,
    TimeProvider timeProvider,
    ILogger<OpcUaDeviceWorker> logger,
    Func<MethodCallConsumer>? methodCallConsumer = null,
    // SDS-CMP-194 — Event queue singleton passed by the host
    EventQueue? eventQueue = null,
    // SDS-CMP-210 — Alarm queue singleton passed by the host
    AlarmQueue? alarmQueue = null,
    // SDS-OPC-395 — System alarm writer passed by the host
    SystemAlarmWriter? systemAlarmWriter = null) : BackgroundService
{
    // SDS-OPC-184 — Retry delay starts at 5000 ms
    internal static readonly TimeSpan InitialRetryDelay = TimeSpan.FromMilliseconds(5000);

    // SDS-OPC-163, SDS-OPC-164 — Bad confirmation wait of at most 1000 ms
    internal static readonly TimeSpan BadConfirmationTimeout = TimeSpan.FromMilliseconds(1000);

    // SDS-OPC-310 — Close budget of 1000 ms on stop and shutdown
    internal static readonly TimeSpan CloseTimeout = TimeSpan.FromMilliseconds(1000);

    // SDS-OPC-160 — Publishing interval above which a Warning is logged
    internal const int PublishingIntervalWarningLimit = 500;

    private readonly Lock _stateLock = new();
    // SDS-OPC-123 — Initial state Stopped
    private DeviceState _state = DeviceState.Stopped;
    private TimeSpan _retryDelay = InitialRetryDelay;
    // SDS-OPC-36 — Stop override held in memory since process start
    private bool _stopOverride;
    // SDS-OPC-212, SDS-OPC-378 — Active tags of the last checked configuration, empty before one
    private IReadOnlyList<Tag> _activeTags = [];
    // SDS-OPC-108 — All tags of the loaded configuration by id
    private Dictionary<Guid, Tag> _loadedTags = [];
    // SDS-OPC-107 — Connection of the running attempt, for write requests
    private IOpcUaConnection? _connection;
    private Device? _device;
    private OpcUaSettings? _settings;
    private long _connectionEndedAt;
    // SDS-OPC-293 — Due time of the pending load retry
    private DateTimeOffset? _reloadDueAt;
    private DeviceCommand _reloadKind;
    // SDS-OPC-290 — Configuration reloaded before closing the connection
    private DeviceConfiguration? _reloaded;
    // SDS-OPC-391 — Whether device state messages are marked configuration outdated
    private bool _configurationOutdated;
    // SDS-OPC-394 — Whether ApplyConfigurationAsync has run once
    private bool _applied;

    private enum Step
    {
        Load,
        Apply,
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

    /// <summary>
    /// Connection of the running connection attempt, or <c>null</c> between attempts.
    /// </summary>
    // SDS-OPC-107 — Current connection behind TagWriter
    internal IOpcUaConnection? Connection => Volatile.Read(ref _connection);

    /// <summary>
    /// Write part of the running connection attempt, or <c>null</c> between attempts.
    /// </summary>
    // SDS-OPC-107, SDS-OPC-359 — Write path sees only the tag writer
    internal IOpcUaTagWriter? TagWriter => Connection;

    /// <summary>
    /// Name of the loaded device, or <c>null</c> before the first load.
    /// </summary>
    // SDS-CMP-143 — Device named in the late call result log
    internal string? DeviceName => Volatile.Read(ref _device)?.Name;

    /// <summary>
    /// Event queue given by the host, read only by tests.
    /// </summary>
    internal EventQueue? EventQueue => eventQueue;

    /// <summary>
    /// Alarm queue given by the host, read only by tests.
    /// </summary>
    internal AlarmQueue? AlarmQueue => alarmQueue;

    /// <summary>
    /// System alarm writer given by the host, read only by tests.
    /// </summary>
    internal SystemAlarmWriter? SystemAlarmWriter => systemAlarmWriter;

    /// <summary>
    /// Finds a tag of the loaded configuration, whatever its type or enabled state.
    /// </summary>
    /// <param name="tagId">Id of the tag.</param>
    /// <param name="tag">The tag, or <c>null</c> when it is not in the loaded configuration.</param>
    /// <returns><c>true</c> when the tag is in the loaded configuration.</returns>
    // SDS-OPC-108 — Tag lookup in the loaded configuration
    internal bool TryGetTag(Guid tagId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Tag? tag)
        => Volatile.Read(ref _loadedTags).TryGetValue(tagId, out tag);

    /// <inheritdoc />
    // SDS-OPC-135 — Loop catches everything except shutdown cancellation
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var step = Step.Load;
        var previous = Step.Load;
        while (!stoppingToken.IsCancellationRequested)
        {
            var current = step;
            try
            {
                step = current switch
                {
                    Step.Load => await LoadAsync(previous, stoppingToken),
                    Step.Apply => await ApplyConfigurationAsync(TakeReloaded(), stoppingToken),
                    Step.LoadFailed => await WaitBeforeReloadAsync(false, stoppingToken),
                    Step.Misconfigured => await WaitBeforeReloadAsync(true, stoppingToken),
                    Step.Idle => await WaitWhileIdleAsync(stoppingToken),
                    Step.Connect => await RunConnectionAsync(stoppingToken),
                    _ => await WaitBeforeRetryAsync(stoppingToken)
                };
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            // SDS-OPC-141 — Error with exception and device name
            catch (Exception ex)
            {
                logger.LogError(ex, "Device {DeviceName} worker step {Step} failed, reloading after the retry delay", _device?.Name, current);
                step = Step.LoadFailed;
            }

            previous = current;
        }
    }

    /// <summary>
    /// Loads the configuration and applies it. After a failed load with a loaded configuration, resumes the previous step.
    /// </summary>
    /// <param name="resume">Step that preceded the load.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-OPC-01, SDS-OPC-281, SDS-OPC-292 — Load, keep the previous step on failure
    private async Task<Step> LoadAsync(Step resume, CancellationToken cancellationToken)
    {
        if (await TryLoadAsync(DeviceCommand.DeviceConfig, cancellationToken) is not { } configuration)
        {
            return _device is null || resume is Step.Load ? Step.LoadFailed : resume;
        }

        return await ApplyConfigurationAsync(configuration, cancellationToken);
    }

    /// <summary>
    /// Loads the configuration from the provider. On failure, logs it, schedules the retry, and returns <c>null</c>.
    /// </summary>
    /// <param name="kind">Configuration command that caused the load.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-OPC-133, SDS-OPC-281 — Load, retry after the retry delay on failure
    private Task<DeviceConfiguration?> TryLoadAsync(DeviceCommand kind, CancellationToken cancellationToken)
    {
        var deviceConfigPending = DeviceConfigPending;
        return CompleteLoadAsync(StartLoad(cancellationToken), kind, deviceConfigPending, cancellationToken);
    }

    /// <summary>
    /// Starts a provider call. A synchronous throw becomes a faulted task, which <see cref="CompleteLoadAsync"/> handles as a failed load.
    /// </summary>
    // SDS-OPC-317 — Synchronous provider throw counts as a failed load
    private Task<DeviceConfiguration> StartLoad(CancellationToken cancellationToken)
    {
        try
        {
            return configurationProvider.GetConfigurationAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            return Task.FromException<DeviceConfiguration>(ex);
        }
    }

    // SDS-OPC-301 — A failed device-config reload is pending
    private bool DeviceConfigPending => _reloadDueAt is not null && _reloadKind == DeviceCommand.DeviceConfig;

    /// <summary>
    /// Awaits a started load. On failure, logs it, schedules the retry, and returns <c>null</c>.
    /// </summary>
    /// <param name="load">The started provider call.</param>
    /// <param name="kind">Configuration command that caused the load.</param>
    /// <param name="deviceConfigPending">Whether a failed device-config reload was pending when the load started.</param>
    /// <param name="cancellationToken">Cancellation token of the worker.</param>
    private async Task<DeviceConfiguration?> CompleteLoadAsync(
        Task<DeviceConfiguration> load, DeviceCommand kind, bool deviceConfigPending, CancellationToken cancellationToken)
    {
        try
        {
            var configuration = await load;
            // A tag reload leaves a pending device reload in place.
            if (kind == DeviceCommand.DeviceConfig || !deviceConfigPending)
            {
                _reloadDueAt = null;
                // SDS-OPC-298 — Clear the outdated flag on a successful load
                SetConfigurationOutdated(false);
            }

            return configuration;
        }
        // SDS-OPC-141, SDS-OPC-292, SDS-OPC-295 — Error or timeout keeps connection and configuration
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Loading the configuration of device {DeviceName} failed, retrying in {Delay} ms",
                _device?.Name, _retryDelay.TotalMilliseconds);
            // SDS-OPC-293 — Retry the load after the retry delay
            _reloadDueAt = timeProvider.GetUtcNow() + _retryDelay;
            _reloadKind = deviceConfigPending ? DeviceCommand.DeviceConfig : kind;
            if (_device is null)
            {
                // SDS-OPC-289, SDS-OPC-291 — Faulted only without loaded configuration, also after stop
                SetState(DeviceState.Faulted);
            }
            else
            {
                // SDS-OPC-298 — Failed reload with a loaded configuration is outdated
                SetConfigurationOutdated(true);
            }

            return null;
        }
    }

    /// <summary>
    /// Reloads the configuration while a connection exists, still handling commands and the end of <paramref name="other"/>.
    /// A stop or configuration command, or the end of <paramref name="other"/>, abandons the load and makes it due at once.
    /// </summary>
    /// <param name="kind">Configuration command that caused the load.</param>
    /// <param name="other">Connection attempt or <see cref="IOpcUaConnection.Completion"/>.</param>
    /// <param name="cancellationToken">Cancellation token of the worker.</param>
    /// <returns>The loaded configuration or <c>null</c>, and whether a stop command abandoned the load.</returns>
    // SDS-OPC-295, SDS-OPC-302 — Reload never blocks stop commands or the connection end
    private async Task<(DeviceConfiguration? Configuration, bool Stop)> ReloadAsync(
        DeviceCommand kind, Task other, CancellationToken cancellationToken)
    {
        var deviceConfigPending = DeviceConfigPending;
        using var loadCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var load = StartLoad(loadCancellation.Token);
        var loadOrOther = Task.WhenAny(load, other);
        while (true)
        {
            var command = await NextCommandAsync(null, loadOrOther, cancellationToken);
            if (command is null && load.IsCompleted)
            {
                return (await CompleteLoadAsync(load, kind, deviceConfigPending, cancellationToken), false);
            }

            if (command == DeviceCommand.Start)
            {
                _stopOverride = false;
                continue;
            }

            await loadCancellation.CancelAsync();
            // The abandoned load may still end later. Its result is not used.
            _ = load.ContinueWith(static t => _ = t.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            _reloadDueAt = timeProvider.GetUtcNow();
            _reloadKind = kind == DeviceCommand.DeviceConfig || command == DeviceCommand.DeviceConfig || deviceConfigPending
                ? DeviceCommand.DeviceConfig
                : DeviceCommand.TagConfig;
            return (null, command == DeviceCommand.Stop);
        }
    }

    private DeviceConfiguration TakeReloaded()
    {
        var configuration = _reloaded!;
        _reloaded = null;
        return configuration;
    }

    /// <summary>
    /// Applies a loaded configuration: runs the configuration checks and chooses the next step.
    /// </summary>
    /// <param name="configuration">The loaded configuration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-OPC-233 — Check the loaded configuration and choose the next step
    private async Task<Step> ApplyConfigurationAsync(DeviceConfiguration configuration, CancellationToken cancellationToken)
    {
        var device = configuration.Device;
        _device = device;
        // SDS-OPC-233 — Device name for the overflow Warnings
        pipeline.DeviceName = device.Name;
        // SDS-CMP-188 — Device name for the event queue log entries
        eventQueue?.DeviceName = device.Name;
        // SDS-CMP-209 — Device name for the alarm queue log entries
        alarmQueue?.DeviceName = device.Name;
        // SDS-OPC-184, SDS-OPC-257 — Retry delay takes a positive reconnect period
        if (device.ReconnectPeriod > 0)
        {
            _retryDelay = TimeSpan.FromMilliseconds(device.ReconnectPeriod);
        }

        // SDS-OPC-394 — Current System alarm states once, before the first checks
        if (!_applied)
        {
            _applied = true;
            systemAlarmWriter?.WriteStart(device.Id, device.Name, State == DeviceState.Misconfigured, _configurationOutdated);
        }

        var settings = await CheckConfigurationAsync(device, cancellationToken);
        if (settings is null)
        {
            return Step.Misconfigured;
        }

        _settings = settings;
        // SDS-CMP-07 — Call queue consumed only while the profile is not None
        methodCallConsumer?.Invoke().SetActive(settings.InterfaceProfile != InterfaceProfile.None);
        // SDS-OPC-160 — Warning for a publishing interval above 500 ms
        if (settings.PublishingInterval > PublishingIntervalWarningLimit)
        {
            OpcUaLog.PublishingIntervalAboveLimit(logger, device.Name, settings.PublishingInterval);
        }

        // SDS-OPC-07, SDS-OPC-212, SDS-OPC-378 — Keep the active tags of the checked configuration
        Volatile.Write(ref _activeTags, ActiveTags(configuration.Tags));
        SetLoadedTags(configuration.Tags);

        // SDS-OPC-06, SDS-OPC-36 — No connection while disabled or stop-overridden
        if (!device.IsEnabled || _stopOverride)
        {
            logger.LogInformation("Device {DeviceName} is not started, enabled {IsEnabled}, stop command {StopOverride}",
                device.Name, device.IsEnabled, _stopOverride);
            // SDS-OPC-210 — Misconfigured to Stopped for a disabled or stop-overridden device
            if (State == DeviceState.Misconfigured)
            {
                SetState(DeviceState.Stopped);
            }

            return Step.Idle;
        }

        // SDS-OPC-209 — Valid enabled configuration starts a connection attempt
        return Step.Connect;
    }

    // SDS-OPC-214, SDS-OPC-289 — Worker-only Misconfigured, also after a stop command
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
            ReportMissingCredential(ex, device.Name);
            return null;
        }

        return settings;
    }

    // SDS-OPC-206, SDS-OPC-357 — Log the missing credential, then Misconfigured
    private void ReportMissingCredential(CredentialException exception, string deviceName)
    {
        logger.LogError(exception, "Device {DeviceName} has no usable credential", deviceName);
        SetState(DeviceState.Misconfigured);
    }

    // SDS-OPC-108 — Publish the tags of the applied configuration to write requests
    private void SetLoadedTags(IReadOnlyList<Tag> tags)
    {
        var loaded = new Dictionary<Guid, Tag>(tags.Count);
        foreach (var tag in tags)
        {
            loaded[tag.Id] = tag;
        }

        Volatile.Write(ref _loadedTags, loaded);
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

    /// <summary>
    /// Waits the retry delay after a load failure or while Misconfigured, then loads again. A configuration command loads at once.
    /// </summary>
    /// <param name="misconfigured"><c>true</c> while Misconfigured, which logs an ignored start command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-OPC-354, SDS-OPC-133, SDS-OPC-134, SDS-OPC-208 — One retry wait for LoadFailed and Misconfigured
    private async Task<Step> WaitBeforeReloadAsync(bool misconfigured, CancellationToken cancellationToken)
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
                case DeviceCommand.Start when misconfigured:
                    // SDS-OPC-207, SDS-OPC-354 — A start command creates no connection
                    logger.LogInformation("Start command for device {DeviceName} ignored while Misconfigured", _device?.Name);
                    break;
                case DeviceCommand.Stop:
                    OnStopCommand();
                    break;
            }
        }
    }

    // SDS-OPC-06 — Wait on the command channel without a connection
    private async Task<Step> WaitWhileIdleAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            switch (await NextCommandAsync(ReloadTimeout(), null, cancellationToken))
            {
                case null:
                    // SDS-OPC-293 — Retry a failed load when due
                    return Step.Load;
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
                    OnStopCommand();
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
            var timeout = ReloadTimeout() is { } reload && reload < remaining ? reload : remaining;
            switch (await NextCommandAsync(timeout, null, cancellationToken))
            {
                case null:
                    // SDS-OPC-293 — A due load retry runs before the next attempt
                    return _reloadDueAt <= timeProvider.GetUtcNow() ? Step.Load : Step.Connect;
                case DeviceCommand.DeviceConfig:
                case DeviceCommand.TagConfig:
                    return Step.Load;
                case DeviceCommand.Start:
                    // SDS-OPC-34 — Start override starts a connection attempt now
                    _stopOverride = false;
                    return Step.Connect;
                case DeviceCommand.Stop:
                    // SDS-OPC-36 — No attempt while stop-overridden
                    OnStopCommand();
                    return Step.Idle;
            }
        }
    }

    // SDS-OPC-36, SDS-OPC-285 — Stop override, Stopped while no session is open
    private void OnStopCommand()
    {
        _stopOverride = true;
        SetState(DeviceState.Stopped);
    }

    // SDS-OPC-41 — One connection from attempt to end, disposed before the next
    private async Task<Step> RunConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = connectionFactory();
        // SDS-OPC-107 — Writes go to the connection of the running attempt
        Volatile.Write(ref _connection, connection);
        // SDS-OPC-172 — Bad timestamp from this connection's last server contact
        Action<DeviceState> onStateChanged = state => OnConnectionStateChanged(connection, state);
        connection.StateChanged += onStateChanged;
        try
        {
            return await DriveConnectionAsync(connection, () => connection.StateChanged -= onStateChanged, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // SDS-OPC-43, SDS-OPC-164 — Bad, then close the session on shutdown
            await PublishBadThenCloseAsync(connection);
            throw;
        }
        finally
        {
            connection.StateChanged -= onStateChanged;
            Volatile.Write(ref _connection, null);
            // SDS-OPC-41, SDS-OPC-179 — Dispose before the retry wait
            await connection.DisposeAsync();
        }
    }

    private async Task<Step> DriveConnectionAsync(IOpcUaConnection connection, Action detachStateChanged, CancellationToken cancellationToken)
    {
        var device = _device!;
        var tagConfigPending = false;
        using (var connectCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            var connect = ConnectAsync(connection, device, connectCancellation.Token);
            while (await NextCommandOrDueReloadAsync(connect, cancellationToken) is { } command)
            {
                switch (command)
                {
                    case DeviceCommand.DeviceConfig:
                        // SDS-OPC-290, SDS-OPC-292, SDS-OPC-355 — Reload first, keep the attempt on failure
                        if (await ReloadDeviceConfigAsync(connection, connect,
                                () => CancelConnectAsync(connectCancellation, connect, device.Name), cancellationToken) is { } next)
                        {
                            return next;
                        }

                        break;
                    case DeviceCommand.Stop:
                        await CancelConnectAsync(connectCancellation, connect, device.Name);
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
                // SDS-OPC-206 — Credential error is Misconfigured, not the failure path
                ReportMissingCredential(ex, device.Name);
                return Step.Misconfigured;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _connectionEndedAt = timeProvider.GetTimestamp();
                LogConnectFailure(device, ex);
                // SDS-OPC-313 — Faulted only for SDS-OPC-63 and 65, otherwise Connecting stays
                if (IsFaultingConnectFailure(ex))
                {
                    SetState(DeviceState.Faulted);
                }

                return Step.RetryConnect;
            }
        }

        if (tagConfigPending && await ApplyTagConfigurationAsync(connection, cancellationToken))
        {
            return await StopAsync(connection);
        }

        while (await NextCommandOrDueReloadAsync(connection.Completion, cancellationToken) is { } command)
        {
            switch (command)
            {
                case DeviceCommand.DeviceConfig:
                    // SDS-OPC-290, SDS-OPC-292, SDS-OPC-355 — Reload first, keep the connection on failure
                    if (await ReloadDeviceConfigAsync(connection, connection.Completion, () => Task.CompletedTask, cancellationToken) is { } next)
                    {
                        return next;
                    }

                    break;
                case DeviceCommand.TagConfig:
                    // SDS-OPC-356 — Stop during the tag reload stops directly
                    if (await ApplyTagConfigurationAsync(connection, cancellationToken))
                    {
                        return await StopAsync(connection);
                    }

                    break;
                case DeviceCommand.Start:
                    // SDS-OPC-34 — Start override, already connected
                    _stopOverride = false;
                    break;
                case DeviceCommand.Stop:
                    return await StopAsync(connection);
            }
        }

        // SDS-OPC-41, SDS-OPC-311 — Disconnected or server silence ends the connection, then retry
        _connectionEndedAt = timeProvider.GetTimestamp();
        var reason = await connection.Completion;
        logger.LogError("Connection of device {DeviceName} ended with {Reason}, starting a new attempt", device.Name, reason);
        // SDS-OPC-312 — Late SDK state events cannot overwrite the worker's state
        detachStateChanged();
        // SDS-OPC-172, SDS-OPC-312 — Connecting before the wait, Bad stamped with last contact
        SetState(DeviceState.Connecting, ContactTimestamp(connection));
        return Step.RetryConnect;
    }

    /// <summary>
    /// Handles a device-config command in the connecting or the connected loop.
    /// </summary>
    /// <param name="connection">Connection of the running attempt.</param>
    /// <param name="other">Connection attempt or <see cref="IOpcUaConnection.Completion"/>.</param>
    /// <param name="beforeLeaving">Action run before a stop or restart leaves the loop.</param>
    /// <param name="cancellationToken">Cancellation token of the worker.</param>
    /// <returns>The next step, or <c>null</c> when the loop continues after a failed reload.</returns>
    // SDS-OPC-355 — Device-config reload shared by both connection loops
    private async Task<Step?> ReloadDeviceConfigAsync(
        IOpcUaConnection connection, Task other, Func<Task> beforeLeaving, CancellationToken cancellationToken)
    {
        var (configuration, stop) = await ReloadAsync(DeviceCommand.DeviceConfig, other, cancellationToken);
        if (stop)
        {
            await beforeLeaving();
            return await StopAsync(connection);
        }

        if (configuration is null)
        {
            return null;
        }

        await beforeLeaving();
        return await RestartWithAsync(connection, configuration);
    }

    // SDS-OPC-290 — Close after a successful reload, restart without delay
    private async Task<Step> RestartWithAsync(IOpcUaConnection connection, DeviceConfiguration configuration)
    {
        await connection.CloseAsync(CancellationToken.None);
        _reloaded = configuration;
        return Step.Apply;
    }

    /// <summary>
    /// Returns the next command, the command of a due load retry, or <c>null</c> when <paramref name="other"/> completes first.
    /// </summary>
    // SDS-OPC-293 — A due load retry acts as its configuration command
    private async Task<DeviceCommand?> NextCommandOrDueReloadAsync(Task other, CancellationToken cancellationToken)
    {
        var command = await NextCommandAsync(ReloadTimeout(), other, cancellationToken);
        if (command is null)
        {
            if (other.IsCompleted || _reloadDueAt is null)
            {
                return null;
            }

            _reloadDueAt = null;
            return _reloadKind;
        }

        // SDS-OPC-301 — Tag change during pending device reload reloads device
        return command == DeviceCommand.TagConfig && _reloadDueAt is not null && _reloadKind == DeviceCommand.DeviceConfig
            ? DeviceCommand.DeviceConfig
            : command;
    }

    private TimeSpan? ReloadTimeout() => _reloadDueAt is { } due ? due - timeProvider.GetUtcNow() : null;

    private async Task ConnectAsync(IOpcUaConnection connection, Device device, CancellationToken cancellationToken)
    {
        // SDS-OPC-378 — Active tags read with Volatile.Read
        await connection.ConnectAsync(device, _settings!, Volatile.Read(ref _activeTags), cancellationToken);
    }

    // SDS-OPC-64, SDS-OPC-314, SDS-OPC-315 — Failed attempt with server status or network error
    private void LogConnectFailure(Device device, Exception exception)
    {
        if (exception is ServiceResultException serviceResult)
        {
            // SDS-OPC-64, SDS-OPC-314 — Status code and message of the server's result
            OpcUaLog.ConnectAttemptFailed(logger, exception, device.Name, serviceResult.StatusCode, serviceResult.LocalizedText.Text);
            return;
        }

        // SDS-OPC-315 — Message of the inner ServiceResult in the exception chain
        OpcUaLog.ConnectAttemptFailed(logger, exception, device.Name, null, InnerServiceResultMessage(exception));
    }

    /// <summary>
    /// Returns the text, or else the additional info, of the innermost <see cref="ServiceResult"/> of the first
    /// <see cref="ServiceResultException"/> in the exception chain, or <c>null</c> when there is none.
    /// </summary>
    // SDS-OPC-315 — Network text from the inner ServiceResult
    internal static string? InnerServiceResultMessage(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is not ServiceResultException { Result: { } result })
            {
                continue;
            }

            while (result.InnerResult is { } inner && !StatusCode.IsGood(inner.StatusCode))
            {
                result = inner;
            }

            return !string.IsNullOrEmpty(result.LocalizedText.Text) ? result.LocalizedText.Text : result.AdditionalInfo;
        }

        return null;
    }

    // SDS-OPC-63, SDS-OPC-65, SDS-OPC-313 — Rejected identity or unreadable PKCS#12 file
    private static bool IsFaultingConnectFailure(Exception exception)
        => exception is ServiceResultException serviceResult && OpcUaMapper.IsUserIdentityRejected(serviceResult.StatusCode)
            || exception is FileNotFoundException or CryptographicException;

    private async Task CancelConnectAsync(CancellationTokenSource connectCancellation, Task connect, string deviceName)
    {
        await connectCancellation.CancelAsync();
        try
        {
            await connect;
        }
        catch (OperationCanceledException)
        {
            // The attempt was abandoned on purpose, so its cancellation is expected.
        }
        // SDS-OPC-141 — Error with exception and device name
        catch (Exception ex)
        {
            logger.LogError(ex, "Abandoned connection attempt of device {DeviceName} failed", deviceName);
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
            // SDS-OPC-378 — Active tags read with Volatile.Read
            await pipeline.PublishAllBadAsync(Volatile.Read(ref _activeTags), timeProvider.GetUtcNow().UtcDateTime)
                .WaitAsync(BadConfirmationTimeout, timeProvider);
        }
        // SDS-OPC-141 — Error with exception and device name
        catch (TimeoutException ex)
        {
            logger.LogError(ex, "Bad values of device {DeviceName} not confirmed within {Timeout} ms, closing the session",
                _device?.Name, BadConfirmationTimeout.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Publishing Bad values of device {DeviceName} failed", _device?.Name);
        }

        // SDS-OPC-310 — Close with a 1000 ms budget, as in SDS-OPC-179
        using var closeTimeout = new CancellationTokenSource(CloseTimeout, timeProvider);
        await connection.CloseAsync(closeTimeout.Token);
    }

    /// <summary>
    /// Reloads the tags and applies the active ones to the open connection.
    /// </summary>
    /// <returns><c>true</c> when a stop command abandoned the reload.</returns>
    // SDS-OPC-32, SDS-OPC-294 — Reload, then apply the active tags only after success
    private async Task<bool> ApplyTagConfigurationAsync(IOpcUaConnection connection, CancellationToken cancellationToken)
    {
        var (configuration, stop) = await ReloadAsync(DeviceCommand.TagConfig, connection.Completion, cancellationToken);
        if (configuration is null)
        {
            return stop;
        }

        var tags = ActiveTags(configuration.Tags);
        try
        {
            await connection.ApplyTagsAsync(tags, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Applying the tag configuration of device {DeviceName} failed", _device?.Name);
            return false;
        }

        // SDS-OPC-378 — Active tags written with Volatile.Write
        Volatile.Write(ref _activeTags, tags);
        SetLoadedTags(configuration.Tags);
        return false;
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

    /// <summary>
    /// Sets the configuration outdated flag, reports it, and writes the System alarm change when the flag changes.
    /// </summary>
    /// <param name="outdated">Whether device state messages are marked configuration outdated.</param>
    // SDS-OPC-391 — Only writer of the outdated flag
    private void SetConfigurationOutdated(bool outdated)
    {
        statePublisher.ReportConfigurationOutdated(outdated);
        if (_configurationOutdated == outdated)
        {
            return;
        }

        _configurationOutdated = outdated;
        // SDS-OPC-392 — Configuration not applied alarm follows the flag
        systemAlarmWriter?.WriteChange(_device!.Id, _device.Name, SystemAlarmCauses.ConfigurationNotApplied, outdated);
    }

    // SDS-OPC-172 — Connecting after a loss carries the last server contact
    private void OnConnectionStateChanged(IOpcUaConnection connection, DeviceState state)
        => SetState(state, state == DeviceState.Connecting ? ContactTimestamp(connection) : null);

    // SDS-OPC-172 — Last server contact, or the current time before any contact
    private static DateTime? ContactTimestamp(IOpcUaConnection connection)
        => connection.LastServerContact == default ? null : connection.LastServerContact;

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

        // SDS-OPC-131 — Publish every state change
        statePublisher.Report(state);

        // SDS-OPC-161 — Bad publication without awaiting it, also Connecting entered from Connected
        if (state is DeviceState.Faulted or DeviceState.Stopped or DeviceState.Misconfigured
            || state == DeviceState.Connecting && previous == DeviceState.Connected)
        {
            PublishAllBad(badTimestamp ?? timeProvider.GetUtcNow().UtcDateTime);
        }

        // SDS-OPC-389 — Entering Misconfigured activates the configuration error alarm
        if (state == DeviceState.Misconfigured)
        {
            systemAlarmWriter?.WriteChange(_device!.Id, _device.Name, SystemAlarmCauses.ConfigurationError, true);
        }
        // SDS-OPC-390 — Leaving Misconfigured clears the configuration error alarm
        else if (previous == DeviceState.Misconfigured)
        {
            systemAlarmWriter?.WriteChange(_device!.Id, _device.Name, SystemAlarmCauses.ConfigurationError, false);
        }
    }

    // SDS-OPC-161, SDS-OPC-212 — Fire-and-forget Bad for the last checked active tags
    private void PublishAllBad(DateTime timestamp)
    {
        try
        {
            // SDS-OPC-378 — Active tags read with Volatile.Read
            _ = pipeline.PublishAllBadAsync(Volatile.Read(ref _activeTags), timestamp)
                .ContinueWith(
                    (task, state) => ((ILogger)state!).LogError(task.Exception, "Publishing Bad values of device {DeviceName} failed", _device?.Name),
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
