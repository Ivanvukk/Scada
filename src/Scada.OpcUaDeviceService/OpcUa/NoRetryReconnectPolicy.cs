using Opc.Ua;
using Opc.Ua.Client;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Reconnect policy that never retries, so a connect makes one attempt and the SDK never reconnects on its own.
/// The worker retries after the reconnect period instead.
/// </summary>
// SDS-OPC-309 — Next-delay methods return null, no SDK retry
internal sealed class NoRetryReconnectPolicy : IReconnectPolicy
{
    /// <summary>Shared instance. The policy holds no state.</summary>
    public static readonly NoRetryReconnectPolicy Instance = new();

    /// <inheritdoc />
    public TimeSpan? GetNextDelay(int attempt, CancellationToken ct = default) => null;

    /// <inheritdoc />
    public bool TryGetNextDelay(int attempt, StatusCode lastStatus, TimeSpan? serverRetryAfter, out TimeSpan? delay,
        CancellationToken ct = default)
    {
        delay = null;
        return true;
    }

    /// <inheritdoc />
    public void Reset()
    {
    }
}
