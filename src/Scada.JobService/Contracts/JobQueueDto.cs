using Scada.JobService.Persistence;

namespace Scada.JobService.Contracts;

/// <summary>
/// A job queue as returned by the job queue endpoints.
/// </summary>
// SDS-JOB-188 — Device, day, state, reason, current job, last change
internal sealed record JobQueueDto(
    Guid DeviceId, DateOnly Day, JobQueueState State, string? Reason, Guid? CurrentJobId, DateTime ChangedAt)
{
    /// <summary>The <see cref="JobQueueDto"/> of <paramref name="queue"/>.</summary>
    public static JobQueueDto From(JobQueue queue) =>
        new(queue.DeviceId, queue.Day, queue.State, queue.Reason, queue.CurrentJobId, queue.ChangedAt);
}

/// <summary>Body of the request that switches a job queue on or off.</summary>
/// <param name="Enabled">True switches it on, false off. Required.</param>
// SDS-JOB-186 — Request body with enabled
internal sealed record JobQueueRequest(bool? Enabled);
