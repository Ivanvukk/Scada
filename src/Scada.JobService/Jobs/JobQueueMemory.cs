using System.Collections.Concurrent;

namespace Scada.JobService.Jobs;

/// <summary>
/// What the job queues share between their steps and the endpoints: one lock per device and the tags of its active job.
/// </summary>
// SDS-JOB-193 — One lock per device, kept for the service lifetime
internal sealed class JobQueueMemory
{
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _locks = new();

    /// <summary>Tags of the active job by device, filled by <see cref="MachineJobReader"/>.</summary>
    // SDS-JOB-190 — Tags per device, read again after a missing value
    public ConcurrentDictionary<Guid, MachineJobTags> Tags { get; } = new();

    /// <summary>Waits for the lock of a device. Disposing the result releases it.</summary>
    /// <param name="deviceId">Id of the device.</param>
    /// <param name="ct">Cancellation token.</param>
    // SDS-JOB-193 — Lock of the queue of one device
    public async Task<IDisposable> LockAsync(Guid deviceId, CancellationToken ct)
    {
        var gate = _locks.GetOrAdd(deviceId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        return new Releaser(gate);
    }

    private sealed class Releaser(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }
}
