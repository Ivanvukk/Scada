using System.Collections.Concurrent;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.OpcUa.Companion;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// OPC UA boundary fake: raises the state changes a real connection raises and records every call.
/// </summary>
internal sealed class FakeOpcUaConnection : IOpcUaConnection
{
    private readonly TaskCompletionSource<ConnectionEndReason> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public event Action<DeviceState>? StateChanged;

    /// <summary>Thrown by <see cref="ConnectAsync"/> after raising Connecting.</summary>
    public Exception? ConnectFailure { get; init; }

    /// <summary>Awaited by <see cref="ConnectAsync"/> before Connected. Null connects at once.</summary>
    public Task? ConnectGate { get; init; }

    /// <summary>Called inside <see cref="CloseAsync"/> before Stopped is raised.</summary>
    public Action? OnClose { get; set; }

    /// <summary>Awaited by <see cref="CloseAsync"/> with its token, as a session close to a silent server. Null closes at once.</summary>
    public Task? CloseGate { get; init; }

    /// <summary>Set when <see cref="CloseAsync"/> starts.</summary>
    public volatile bool CloseStarted;

    /// <summary>Set when the token passed to <see cref="CloseAsync"/> cancelled the wait on <see cref="CloseGate"/>.</summary>
    public volatile bool CloseCancelled;

    public IReadOnlyList<Tag>? ConnectedTags { get; private set; }

    /// <summary>Server data types of the Output tags, as the DataType read of a real connection fills them.</summary>
    public ConcurrentDictionary<Guid, BuiltInType> DataTypes { get; } = new();

    public IReadOnlyDictionary<Guid, BuiltInType> OutputDataTypes => DataTypes;

    /// <summary>Session handed to the method call path. Null by default, as before a connect.</summary>
    public Opc.Ua.Client.ISession? Session { get; set; }

    /// <summary>Facet that <see cref="IOpcUaConnection.MissingFacet"/> returns for any object path. Null by default.</summary>
    public ProfileFacet? Missing { get; set; }

    /// <summary>Object paths handed to <see cref="IOpcUaConnection.MissingFacet"/>.</summary>
    public ConcurrentQueue<IReadOnlyList<(string? NamespaceUri, string Name)>> FacetQueries { get; } = new();

    ProfileFacet? IOpcUaConnection.MissingFacet(IReadOnlyList<(string? NamespaceUri, string Name)> objectPath)
    {
        FacetQueries.Enqueue(objectPath);
        return objectPath.Count == 0 ? null : Missing;
    }

    /// <summary>Every write sent to the server, in call order.</summary>
    public ConcurrentQueue<(Tag Tag, Variant Value)> Writes { get; } = new();

    /// <summary>Answers a write after recording it. Null answers Good at once.</summary>
    public Func<Tag, Variant, CancellationToken, Task<StatusCode>>? OnWrite { get; set; }

    public Task<StatusCode> WriteAsync(Tag tag, Variant value, CancellationToken cancellationToken)
    {
        Writes.Enqueue((tag, value));
        return OnWrite?.Invoke(tag, value, cancellationToken) ?? Task.FromResult<StatusCode>(StatusCodes.Good);
    }

    public ConcurrentQueue<IReadOnlyList<Tag>> AppliedTags { get; } = new();

    public int CloseCount;

    public int DisposeCount;

    public Task<ConnectionEndReason> Completion => _completion.Task;

    /// <summary>Called on every read of <see cref="LastServerContact"/>, before the value is returned.</summary>
    public Action? OnContactRead { get; set; }

    public DateTime LastServerContact
    {
        get
        {
            OnContactRead?.Invoke();
            return _lastServerContact;
        }
        set => _lastServerContact = value;
    }

    private DateTime _lastServerContact;

    /// <summary>Raises <paramref name="state"/> as a late SDK connection-state event would.</summary>
    public void RaiseState(DeviceState state) => StateChanged?.Invoke(state);

    public async Task ConnectAsync(Device device, OpcUaSettings settings, IReadOnlyList<Tag> tags, CancellationToken cancellationToken)
    {
        StateChanged?.Invoke(DeviceState.Connecting);
        if (ConnectFailure is not null)
        {
            throw ConnectFailure;
        }

        if (ConnectGate is not null)
        {
            await ConnectGate.WaitAsync(cancellationToken);
        }

        ConnectedTags = tags;
        StateChanged?.Invoke(DeviceState.Connected);
    }

    public Task ApplyTagsAsync(IReadOnlyList<Tag> tags, CancellationToken cancellationToken)
    {
        AppliedTags.Enqueue(tags);
        return Task.CompletedTask;
    }

    public async Task CloseAsync(CancellationToken cancellationToken)
    {
        CloseStarted = true;
        if (CloseGate is { } gate)
        {
            // A real connection logs a failed or cancelled close and never rethrows it.
            try
            {
                await gate.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                CloseCancelled = true;
            }
        }

        OnClose?.Invoke();
        Interlocked.Increment(ref CloseCount);
        StateChanged?.Invoke(DeviceState.Stopped);
    }

    /// <summary>Simulates the SDK reporting Disconnected: the state maps to Connecting and Completion completes.</summary>
    public void Disconnect()
    {
        StateChanged?.Invoke(DeviceState.Connecting);
        _completion.TrySetResult(ConnectionEndReason.Disconnected);
    }

    /// <summary>Simulates the SDK reporting Reconnecting, which maps to Connecting.</summary>
    public void StartReconnecting() => StateChanged?.Invoke(DeviceState.Connecting);

    /// <summary>Simulates the silence watchdog: Completion completes with ServerSilent and no state is raised.</summary>
    public void FallSilent() => _completion.TrySetResult(ConnectionEndReason.ServerSilent);

    public ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref DisposeCount);
        return ValueTask.CompletedTask;
    }
}
