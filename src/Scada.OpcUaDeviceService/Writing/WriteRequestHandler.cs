using System.Threading.Channels;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Diagnostics;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.Messaging;

namespace Scada.OpcUaDeviceService.Writing;

/// <summary>
/// Checks each write request, converts its value, and writes it to the server in arrival order per tag.
/// Every request gets exactly one reply: the server status code, a rejection reason, or outcome unknown.
/// </summary>
public sealed class WriteRequestHandler(OpcUaDeviceWorker worker, TimeProvider timeProvider, ILogger<WriteRequestHandler> logger) : IDisposable
{
    /// <summary>
    /// Largest request age that is still written.
    /// </summary>
    // SDS-OPC-113 — Request age limit of 5000 ms
    internal static readonly TimeSpan MaxRequestAge = TimeSpan.FromMilliseconds(5000);

    /// <summary>
    /// Time after the receipt of a request at which a request without a server result is replied to.
    /// </summary>
    // SDS-OPC-117 — Write cutoff 4500 ms after receipt
    internal static readonly TimeSpan WriteCutoff = TimeSpan.FromMilliseconds(4500);

    private readonly Lock _queuesLock = new();
    // SDS-OPC-119 — One write channel per tag
    private readonly Dictionary<Guid, Channel<WriteJob>> _queues = [];
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>
    /// Handles one received write request. Returns at once: the reply follows through <paramref name="reply"/>.
    /// </summary>
    /// <param name="request">Received write request.</param>
    /// <param name="reply">Sends the reply of the request. Never throws.</param>
    public void Handle(WriteValueRequest request, Func<WriteValueResponse, Task> reply)
    {
        var receivedAt = timeProvider.GetUtcNow();
        var job = new WriteJob(reply);
        // SDS-OPC-117 — Write cutoff starts at the receipt
        job.SetCutoff(timeProvider.CreateTimer(OnCutoff, job, WriteCutoff, Timeout.InfiniteTimeSpan));

        if (Check(request, receivedAt, job) is { } reason)
        {
            job.TryReply(WriteValueResponse.Rejected(reason));
            job.StopCutoff();
            return;
        }

        // SDS-OPC-119 — Queue in consumer arrival order
        Queue(job.Tag!.Id).Writer.TryWrite(job);
    }

    /// <summary>
    /// Runs the checks of a request and converts its value into <paramref name="job"/>.
    /// </summary>
    /// <returns>The rejection reason, or <c>null</c> when the request may be written.</returns>
    private WriteRejectReason? Check(WriteValueRequest request, DateTimeOffset receivedAt, WriteJob job)
    {
        // SDS-OPC-108 — Tag not in the loaded configuration
        if (!worker.TryGetTag(request.TagId, out var tag))
        {
            return WriteRejectReason.UnknownTag;
        }

        // SDS-OPC-109 — Disabled tag
        if (!tag.IsEnabled)
        {
            return WriteRejectReason.TagDisabled;
        }

        // SDS-OPC-110 — Input tag
        if (tag.TagType == TagType.Input)
        {
            return WriteRejectReason.InputTag;
        }

        // SDS-OPC-111 — Read-only data access of the tag
        if (tag.DataAccess == DataAccess.ReadOnly)
        {
            return WriteRejectReason.ReadOnly;
        }

        // SDS-OPC-112, SDS-OPC-359 — Device not Connected
        if (worker.State != DeviceState.Connected || worker.TagWriter is not { } connection)
        {
            return WriteRejectReason.NotConnected;
        }

        // SDS-OPC-113 — Request age above 5000 ms
        if (receivedAt - ToUtc(request.RequestTimestamp) > MaxRequestAge)
        {
            return WriteRejectReason.RequestTooOld;
        }

        // SDS-OPC-115, SDS-OPC-116 — Unknown server data type cannot be converted
        if (!connection.OutputDataTypes.TryGetValue(tag.Id, out var builtInType))
        {
            return WriteRejectReason.ConversionFailed;
        }

        // SDS-OPC-115, SDS-OPC-116, SDS-OPC-221 — Convert, reject before any server write
        if (WriteValueConverter.TryConvert(request.Value, builtInType, out var value) is { } conversionFailure)
        {
            return conversionFailure;
        }

        job.Tag = tag;
        job.Value = value;
        return null;
    }

    private static DateTimeOffset ToUtc(DateTime timestamp) => timestamp.Kind switch
    {
        DateTimeKind.Local => timestamp.ToUniversalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc),
        _ => timestamp
    };

    // SDS-OPC-119 — Channel and dispatcher created on a tag's first request
    private Channel<WriteJob> Queue(Guid tagId)
    {
        lock (_queuesLock)
        {
            if (!_queues.TryGetValue(tagId, out var queue))
            {
                queue = Channel.CreateUnbounded<WriteJob>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
                _queues[tagId] = queue;
                _ = DispatchAsync(queue.Reader, _stopping.Token);
            }

            return queue;
        }
    }

    // SDS-OPC-119 — One dispatcher per tag, dispatch concurrency 1
    private async Task DispatchAsync(ChannelReader<WriteJob> reader, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var job in reader.ReadAllAsync(cancellationToken))
            {
                await DispatchOneAsync(job, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The handler is disposed at shutdown.
        }
    }

    private async Task DispatchOneAsync(WriteJob job, CancellationToken cancellationToken)
    {
        var tag = job.Tag!;
        // SDS-OPC-120, SDS-OPC-359 — Send only after Pending to Dispatched succeeded
        if (worker.TagWriter is not { } connection || !job.TryDispatch())
        {
            return;
        }

        StatusCode status;
        // SDS-OPC-141 — A failed Write call is logged, the cutoff replies
        try
        {
            status = await connection.WriteAsync(tag, job.Value, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Writing tag {TagName} ({TagId}) failed", tag.Name, tag.Id);
            return;
        }

        // SDS-OPC-118 — Reply the server status code
        if (job.TryReply(WriteValueResponse.ServerStatus(status.Code)))
        {
            job.StopCutoff();
            return;
        }

        // SDS-OPC-224 — Result after the cutoff replied outcome unknown
        OpcUaLog.LateWriteResult(logger, tag.Name, tag.Id, status);
    }

    // SDS-OPC-189, SDS-OPC-191 — Timeout before dispatch, outcome unknown after
    private static void OnCutoff(object? state)
    {
        var job = (WriteJob)state!;
        job.StopCutoff();
        if (job.TryTimeOut())
        {
            job.TryReply(WriteValueResponse.Rejected(WriteRejectReason.Timeout));
            return;
        }

        if (job.State == WriteJob.Dispatched)
        {
            job.TryReply(WriteValueResponse.OutcomeUnknown);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }
}
