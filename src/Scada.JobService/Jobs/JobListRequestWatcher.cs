using System.Text.Json;
using Scada.JobService.Devices;

namespace Scada.JobService.Jobs;

/// <summary>
/// Answers each job list request of a machine with the machine's jobs of today.
/// </summary>
/// <param name="scopes">Creates the scope of each poll and each answer.</param>
/// <param name="timeProvider">Clock of the polls and of today.</param>
/// <param name="logger">Logger of the service.</param>
// SDS-JOB-170 — Background service polling the job list requests
internal sealed partial class JobListRequestWatcher(
    IServiceScopeFactory scopes, TimeProvider timeProvider, ILogger<JobListRequestWatcher> logger) : BackgroundService
{
    /// <summary>BrowseName of the event with which a machine asks for a cyclic job list.</summary>
    // SDS-JOB-170 — Event type RequestCyclicJobListEventType of OPC 40083
    internal const string RequestEventTypeName = "RequestCyclicJobListEventType";

    // SDS-JOB-170 — One poll every 1000 ms
    private static readonly TimeSpan Period = TimeSpan.FromMilliseconds(1000);

    // SDS-JOB-171 — Requests of the latest answer, null before the first answer
    private HashSet<(Guid DeviceId, string EventId)>? _seen;
    private bool _failing;

    /// <inheritdoc />
    // SDS-JOB-170 — Poll at start, then every 1000 ms
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(Period, timeProvider);
            do
            {
                await PollAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is stopping.
        }
    }

    // SDS-JOB-171, SDS-JOB-172 — Only new requests, one answer per device and poll
    private async Task PollAsync(CancellationToken ct)
    {
        if (await ReadRequestsAsync(ct) is not { } requests)
        {
            return;
        }

        var seen = _seen;
        _seen = [.. requests.Select(r => (r.DeviceId, r.EventId))];
        if (seen is null)
        {
            return;
        }

        var devices = requests.Where(r => !seen.Contains((r.DeviceId, r.EventId))).Select(r => r.DeviceId).Distinct();
        await Task.WhenAll(devices.Select(deviceId => AnswerAsync(deviceId, ct)));
    }

    // SDS-JOB-173 — Failure logged once until the next ok answer, polls continue
    private async Task<IReadOnlyList<DeviceEventDto>?> ReadRequestsAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var requests = await scope.ServiceProvider.GetRequiredService<EventClient>().GetLatestAsync(RequestEventTypeName, ct);
            _failing = false;
            return requests;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            if (!_failing)
            {
                _failing = true;
                Log.ReadFailed(logger, ex);
            }

            return null;
        }
    }

    // SDS-JOB-172, SDS-JOB-175 — Send today's jobs, a failed answer is logged
    private async Task AnswerAsync(Guid deviceId, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
            var (count, failureReason) = await scope.ServiceProvider.GetRequiredService<JobSender>().SendDeviceDayAsync(deviceId, today, ct);
            if (failureReason is null)
            {
                Log.Answered(logger, deviceId, count);
            }
            else
            {
                Log.AnswerNotSent(logger, deviceId, failureReason);
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log.AnswerFailed(logger, ex, deviceId);
        }
    }

    /// <summary>Source-generated log methods.</summary>
    private static partial class Log
    {
        // SDS-JOB-173 — Failed read at Error with the exception
        [LoggerMessage(Level = LogLevel.Error, Message = "Job list requests cannot be read from the EventService, trying again every second")]
        public static partial void ReadFailed(ILogger logger, Exception exception);

        // SDS-JOB-172 — Answered request at Information
        [LoggerMessage(Level = LogLevel.Information, Message = "Device {DeviceId} asked for its job list, jobs of today in the list: {Count}")]
        public static partial void Answered(ILogger logger, Guid deviceId, int count);

        // SDS-JOB-175 — List not taken by the machine at Error
        [LoggerMessage(Level = LogLevel.Error, Message = "The job list for device {DeviceId} was not sent: {Reason}")]
        public static partial void AnswerNotSent(ILogger logger, Guid deviceId, string reason);

        // SDS-JOB-175 — Failed answer at Error with the exception
        [LoggerMessage(Level = LogLevel.Error, Message = "The job list request of device {DeviceId} could not be answered")]
        public static partial void AnswerFailed(ILogger logger, Exception exception, Guid deviceId);
    }
}
