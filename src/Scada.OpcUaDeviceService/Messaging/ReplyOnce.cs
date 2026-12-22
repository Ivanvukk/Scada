namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// One received request with its single reply and the cutoff timer that replies when no result came in time.
/// </summary>
/// <param name="reply">Sends the reply of the request. Never throws.</param>
/// <typeparam name="TResponse">Reply type of the request.</typeparam>
internal class ReplyOnce<TResponse>(Func<TResponse, Task> reply)
{
    // SDS-OPC-190, SDS-CMP-80 — Replied flag
    private int _replied;
    private ITimer? _cutoff;

    /// <summary>
    /// Whether the request has been replied to.
    /// </summary>
    public bool Replied => Volatile.Read(ref _replied) != 0;

    /// <summary>
    /// Sends <paramref name="response"/> unless the request has been replied to already.
    /// </summary>
    /// <param name="response">Reply to send.</param>
    /// <returns><c>true</c> when this call sent the reply.</returns>
    // SDS-OPC-190, SDS-CMP-80 — At most one reply, guarded by Interlocked.Exchange
    public bool TryReply(TResponse response)
    {
        if (Interlocked.Exchange(ref _replied, 1) != 0)
        {
            return false;
        }

        _ = reply(response);
        return true;
    }

    /// <summary>
    /// Keeps the timer of the cutoff, so it is disposed with the request.
    /// </summary>
    /// <param name="cutoff">Timer started at the receipt of the request.</param>
    public void SetCutoff(ITimer cutoff) => Volatile.Write(ref _cutoff, cutoff);

    /// <summary>
    /// Stops the timer of the cutoff.
    /// </summary>
    public void StopCutoff() => Interlocked.Exchange(ref _cutoff, null)?.Dispose();
}
