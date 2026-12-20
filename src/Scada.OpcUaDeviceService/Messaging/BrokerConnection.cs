using RabbitMQ.Client;

namespace Scada.OpcUaDeviceService.Messaging;

/// <summary>
/// Broker connection settings and the start-up retry loop shared by every broker class of the service.
/// </summary>
// SDS-OPC-349, SDS-OPC-350 — Shared broker factory and start-up retry
internal static class BrokerConnection
{
    /// <summary>
    /// Wait between two failed start-up attempts.
    /// </summary>
    // SDS-OPC-195, SDS-OPC-350 — Start retry delay of 5000 ms
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(5000);

    /// <summary>
    /// Creates the connection factory of one broker connection.
    /// </summary>
    /// <param name="options">Broker connection settings.</param>
    /// <returns>A factory for a recovering connection to <see cref="RabbitMqOptions.Uri"/>.</returns>
    // SDS-OPC-349 — One place for the connection factory settings
    internal static ConnectionFactory CreateFactory(RabbitMqOptions options) => new ConnectionFactory
    {
        // SDS-OPC-247 — Connect to RabbitMq:Uri
        Uri = options.Uri,
        // SDS-OPC-102 — Automatic connection recovery enabled
        AutomaticRecoveryEnabled = true,
        // SDS-OPC-336 — Heartbeat of 10 s
        RequestedHeartbeat = RabbitMqOptions.RequestedHeartbeat
    };

    /// <summary>
    /// Runs <paramref name="attempt"/> until it succeeds, waiting <see cref="RetryDelay"/> after each failure.
    /// </summary>
    /// <param name="attempt">The start-up attempt.</param>
    /// <param name="logFailure">The caller's own log call for a failed attempt.</param>
    /// <param name="timeProvider">Time provider for the wait.</param>
    /// <param name="stoppingToken">Ends the loop and the wait.</param>
    /// <returns><c>true</c> when an attempt succeeded, <c>false</c> when <paramref name="stoppingToken"/> was cancelled.</returns>
    // SDS-OPC-195, SDS-OPC-350 — Retry the start-up attempt every 5000 ms
    internal static async Task<bool> RetryUntilSucceededAsync(
        Func<CancellationToken, Task> attempt,
        Action<Exception> logFailure,
        TimeProvider timeProvider,
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await attempt(stoppingToken);
                return true;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return false;
            }
            catch (Exception ex)
            {
                logFailure(ex);
            }

            try
            {
                await Task.Delay(RetryDelay, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        return false;
    }
}
