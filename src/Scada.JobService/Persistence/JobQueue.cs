namespace Scada.JobService.Persistence;

/// <summary>
/// The job queue of one device: runs the jobs of one day one after another.
/// </summary>
// SDS-JOB-184 — One queue per device
internal sealed class JobQueue
{
    /// <summary>Id of the device, the key.</summary>
    public Guid DeviceId { get; set; }

    /// <summary>Day whose jobs the queue runs.</summary>
    public DateOnly Day { get; set; }

    /// <summary>Whether the queue is off, on, or waiting for the user.</summary>
    public JobQueueState State { get; set; }

    /// <summary>Why the queue waits or was switched off, or null.</summary>
    public string? Reason { get; set; }

    /// <summary>Id of the starting or running job, or null.</summary>
    public Guid? CurrentJobId { get; set; }

    /// <summary>Id of the job that waits for the user, or null.</summary>
    public Guid? NextJobId { get; set; }

    /// <summary>Whether the user confirmed the job of <see cref="NextJobId"/>.</summary>
    public bool Confirmed { get; set; }

    /// <summary>UTC time of the last start, or null without a current job.</summary>
    public DateTime? StartedAt { get; set; }

    /// <summary>UTC time of the last change that a user can see.</summary>
    public DateTime ChangedAt { get; set; }
}

/// <summary>
/// State of a job queue.
/// </summary>
// SDS-JOB-185 — Queue states stored as integers
internal enum JobQueueState
{
    /// <summary>The queue starts no job.</summary>
    Off = 0,

    /// <summary>The queue runs its jobs.</summary>
    On = 1,

    /// <summary>The queue waits until the user confirms its next job.</summary>
    Waiting = 2,
}
