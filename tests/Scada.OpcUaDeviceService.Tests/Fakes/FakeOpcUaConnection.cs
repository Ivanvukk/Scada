using System.Collections.Concurrent;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.OpcUa;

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

    public IReadOnlyList<Tag>? ConnectedTags { get; private set; }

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

    public Task CloseAsync(CancellationToken cancellationToken)
    {
        OnClose?.Invoke();
        Interlocked.Increment(ref CloseCount);
        StateChanged?.Invoke(DeviceState.Stopped);
        return Task.CompletedTask;
    }

    /// <summary>Simulates the SDK reporting Disconnected: the state maps to Faulted and Completion completes.</summary>
    public void StopReconnecting()
    {
        StateChanged?.Invoke(DeviceState.Faulted);
        _completion.TrySetResult(ConnectionEndReason.Disconnected);
    }

    /// <summary>Simulates the SDK reporting Reconnecting.</summary>
    public void StartReconnecting() => StateChanged?.Invoke(DeviceState.Reconnecting);

    /// <summary>Simulates the silence watchdog: Completion completes with ServerSilent and no state is raised.</summary>
    public void FallSilent() => _completion.TrySetResult(ConnectionEndReason.ServerSilent);

    public ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref DisposeCount);
        return ValueTask.CompletedTask;
    }
}
