namespace Scada.JobService.Persistence;

/// <summary>
/// Run state of a production job, set by the job queue of its device.
/// </summary>
// SDS-JOB-183 — Run state values stored as integers
internal enum JobRunState
{
    /// <summary>No job queue has run the job.</summary>
    NotRun = 0,

    /// <summary>The job is being started, and the machine has not reported it in production yet.</summary>
    Starting = 1,

    /// <summary>The machine reported the job in production.</summary>
    Running = 2,

    /// <summary>The machine reported the job as finished.</summary>
    Finished = 3,

    /// <summary>The job queue ended while it ran the job.</summary>
    Stopped = 4,
}
