using System.Text.Json;
using ImmSim.OpcUaServer.Server;
using Microsoft.Extensions.Logging;
using TcEventLoggerAdsProxyLib;
using TwinCAT.Ads;

namespace ImmSim.OpcUaServer.Beckhoff;

/// <summary>Turns the PLC cycle messages of the TwinCAT EventLogger into cycle parameter events of the machine.</summary>
/// <param name="nodes">Node manager that sends the events.</param>
/// <param name="amsNetId">AMS Net ID of the TwinCAT target.</param>
/// <param name="eventClass">Event class of the cycle message.</param>
/// <param name="eventId">Event ID of the cycle message.</param>
/// <param name="logger">Logger.</param>
internal sealed class AdsEventBridge(ImmSimNodeManager nodes, AmsNetId amsNetId, Guid eventClass, uint eventId, ILogger logger)
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    /// <summary>Keeps the EventLogger connected until cancellation.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        TcEventLogger? eventLogger = null;
        try
        {
            while (true)
            {
                if (eventLogger is not { IsConnected: true })
                {
                    eventLogger?.Dispose();
                    eventLogger = null;
                    try
                    {
                        eventLogger = new TcEventLogger();
                        eventLogger.MessageSent += OnMessageSent;
                        // The library takes an empty address for this machine
                        eventLogger.Connect(amsNetId.Equals(AmsNetId.LocalHost) ? "" : amsNetId.ToString());
                        logger.LogInformation("EventLogger connected to {AmsNetId}", amsNetId);
                    }
                    catch (Exception e)
                    {
                        logger.LogWarning("EventLogger connection to {AmsNetId} is down, next attempt in {Delay} s: {Error}",
                            amsNetId, CheckInterval.TotalSeconds, e.Message);
                    }
                }

                await Task.Delay(CheckInterval, cancellationToken);
            }
        }
        finally
        {
            eventLogger?.Dispose();
        }
    }

    // Runs on a native EventLogger thread, so no exception may leave it
    private void OnMessageSent(TcMessage message)
    {
        try
        {
            if (message.EventClass != eventClass || message.EventId != eventId)
            {
                logger.LogInformation("EventLogger message ignored: class {EventClass}, ID {EventId}, JSON {Json}",
                    message.EventClass, message.EventId, message.JsonAttribute);
                return;
            }

            using var json = JsonDocument.Parse(message.JsonAttribute);
            nodes.FireCycleParameterEvent(json.RootElement);
            logger.LogInformation("Cycle parameter event sent: {Json}", message.JsonAttribute);
        }
        catch (Exception e)
        {
            logger.LogError(e, "A cycle message of the PLC was not sent as an OPC UA event");
        }
    }
}
