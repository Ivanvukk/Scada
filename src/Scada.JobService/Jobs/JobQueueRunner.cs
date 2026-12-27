using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Scada.JobService.Persistence;

namespace Scada.JobService.Jobs;

/// <summary>
/// Runs the job queues that are on or waiting, one step each every second.
/// </summary>
/// <param name="scopes">Creates the scope of each step.</param>
/// <param name="memory">Locks of the devices.</param>
/// <param name="timeProvider">Clock of the steps.</param>
/// <param name="logger">Logger of the service.</param>
// SDS-JOB-192 — Background service of the job queues
internal sealed partial class JobQueueRunner(
    IServiceScopeFactory scopes, JobQueueMemory memory, TimeProvider timeProvider, ILogger<JobQueueRunner> logger) : BackgroundService
{
    // SDS-JOB-192 — One step every 1000 ms
    private static readonly TimeSpan Period = TimeSpan.FromMilliseconds(1000);

    // SDS-JOB-201 — Devices whose latest read failed
    private readonly ConcurrentDictionary<Guid, bool> _unavailable = new();

    /// <inheritdoc />
    // SDS-JOB-192 — Step at start, then every 1000 ms
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(Period, timeProvider);
            do
            {
                await StepAllAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is stopping.
        }
    }

    private async Task StepAllAsync(CancellationToken ct)
    {
        try
        {
            List<Guid> devices;
            await using (var scope = scopes.CreateAsyncScope())
            {
                devices = await scope.ServiceProvider.GetRequiredService<JobDbContext>().JobQueues
                    .Where(q => q.State != JobQueueState.Off).Select(q => q.DeviceId).ToListAsync(ct);
            }

            await Task.WhenAll(devices.Select(deviceId => StepAsync(deviceId, ct)));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // The queues themselves cannot be read or stored, so there is no queue to switch off.
            Log.QueuesFailed(logger, ex);
        }
    }

    // SDS-JOB-193, SDS-JOB-200 — One step under the lock, off on an error
    private async Task StepAsync(Guid deviceId, CancellationToken ct)
    {
        using var held = await memory.LockAsync(deviceId, ct);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            LogAvailability(deviceId, await scope.ServiceProvider.GetRequiredService<JobQueueStepper>().StepAsync(deviceId, ct));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log.StepFailed(logger, ex, deviceId);
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobDbContext>();
            var queue = await db.JobQueues.FirstAsync(q => q.DeviceId == deviceId, ct);
            await scope.ServiceProvider.GetRequiredService<JobQueueStepper>().SwitchOffAsync(queue, $"Error: {ex.Message}", ct);
        }
    }

    // SDS-JOB-201 — Logged once until the next successful read
    private void LogAvailability(Guid deviceId, Exception? failure)
    {
        if (failure is null)
        {
            _unavailable.TryRemove(deviceId, out _);
        }
        else if (_unavailable.TryAdd(deviceId, true))
        {
            Log.StatusUnavailable(logger, failure, deviceId);
        }
    }

    /// <summary>Source-generated log methods.</summary>
    private static partial class Log
    {
        // SDS-JOB-201 — Failed read at Error with the exception
        [LoggerMessage(Level = LogLevel.Error, Message = "The machine status of device {DeviceId} cannot be read, its job queue waits")]
        public static partial void StatusUnavailable(ILogger logger, Exception exception, Guid deviceId);

        // SDS-JOB-200 — Failed step at Error with the exception
        [LoggerMessage(Level = LogLevel.Error, Message = "The job queue of device {DeviceId} failed and is switched off")]
        public static partial void StepFailed(ILogger logger, Exception exception, Guid deviceId);

        // SDS-JOB-200 — Unreadable queues at Error with the exception
        [LoggerMessage(Level = LogLevel.Error, Message = "The job queues cannot be read or stored")]
        public static partial void QueuesFailed(ILogger logger, Exception exception);
    }
}
