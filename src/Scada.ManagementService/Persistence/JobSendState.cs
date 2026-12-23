namespace Scada.ManagementService.Persistence;

/// <summary>
/// Send state of a production job.
/// </summary>
// SDS-JOB-03 — Send state values stored as integers
internal enum JobSendState
{
    /// <summary>The job was never sent.</summary>
    NotSent = 0,

    /// <summary>The device accepted the last send.</summary>
    Sent = 1,

    /// <summary>The last send failed.</summary>
    SendFailed = 2,
}
