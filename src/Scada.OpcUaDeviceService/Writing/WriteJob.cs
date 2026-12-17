using Opc.Ua;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Messaging;

namespace Scada.OpcUaDeviceService.Writing;

/// <summary>
/// One received write request on its way to the server, with its dispatch state and its single reply.
/// </summary>
/// <param name="reply">Sends the reply of the request. Never throws.</param>
// SDS-OPC-119, SDS-OPC-188 — Queued write with one atomic state
internal sealed class WriteJob(Func<WriteValueResponse, Task> reply)
{
    /// <summary>State before the dispatcher sent the write and before the write cutoff.</summary>
    public const int Pending = 0;

    /// <summary>State after the dispatcher took the write to send it.</summary>
    public const int Dispatched = 1;

    /// <summary>State after the write cutoff took the write before it was sent.</summary>
    public const int TimedOut = 2;

    // SDS-OPC-188 — One int state, Pending to Dispatched or TimedOut
    private int _state = Pending;
    // SDS-OPC-190 — Replied flag
    private int _replied;
    private ITimer? _cutoff;

    /// <summary>
    /// Output tag to write, set once the request passed every check.
    /// </summary>
    public Tag? Tag { get; set; }

    /// <summary>
    /// Value converted to the server data type, set once the request passed every check.
    /// </summary>
    public Variant Value { get; set; }

    /// <summary>
    /// Current state: <see cref="Pending"/>, <see cref="Dispatched"/>, or <see cref="TimedOut"/>.
    /// </summary>
    public int State => Volatile.Read(ref _state);

    /// <summary>
    /// Whether the request has been replied to.
    /// </summary>
    public bool Replied => Volatile.Read(ref _replied) != 0;

    /// <summary>
    /// Moves the state from <see cref="Pending"/> to <see cref="Dispatched"/>.
    /// </summary>
    /// <returns><c>true</c> when this call made the move, so the write may be sent.</returns>
    // SDS-OPC-120, SDS-OPC-188 — Pending to Dispatched by CompareExchange
    public bool TryDispatch() => Interlocked.CompareExchange(ref _state, Dispatched, Pending) == Pending;

    /// <summary>
    /// Moves the state from <see cref="Pending"/> to <see cref="TimedOut"/>.
    /// </summary>
    /// <returns><c>true</c> when this call made the move, so the write is never sent.</returns>
    // SDS-OPC-188, SDS-OPC-189 — Pending to TimedOut by CompareExchange
    public bool TryTimeOut() => Interlocked.CompareExchange(ref _state, TimedOut, Pending) == Pending;

    /// <summary>
    /// Sends <paramref name="response"/> unless the request has been replied to already.
    /// </summary>
    /// <param name="response">Reply to send.</param>
    /// <returns><c>true</c> when this call sent the reply.</returns>
    // SDS-OPC-190 — At most one reply, guarded by Interlocked.Exchange
    public bool TryReply(WriteValueResponse response)
    {
        if (Interlocked.Exchange(ref _replied, 1) != 0)
        {
            return false;
        }

        _ = reply(response);
        return true;
    }

    /// <summary>
    /// Keeps the timer of the write cutoff, so it is disposed with the job.
    /// </summary>
    /// <param name="cutoff">Timer started at the receipt of the request.</param>
    public void SetCutoff(ITimer cutoff) => Volatile.Write(ref _cutoff, cutoff);

    /// <summary>
    /// Stops the timer of the write cutoff.
    /// </summary>
    public void StopCutoff() => Interlocked.Exchange(ref _cutoff, null)?.Dispose();
}
