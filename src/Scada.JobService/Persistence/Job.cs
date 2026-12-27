namespace Scada.JobService.Persistence;

/// <summary>
/// A production job planned for one device on one day.
/// </summary>
// SDS-JOB-01 — Device, planned day, job name, texts, continue flag, mould
internal sealed class Job
{
    /// <summary>Id of the job, the key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Id of the device the job is planned for.</summary>
    public Guid DeviceId { get; set; }

    /// <summary>Calendar day the job is planned for.</summary>
    public DateOnly PlannedDay { get; set; }

    /// <summary>Local time of day on <see cref="PlannedDay"/> the job is planned to start, in minutes.</summary>
    // SDS-JOB-125 — Planned start as local time of day
    public TimeOnly PlannedStart { get; set; }

    /// <summary>Job name, required.</summary>
    public string JobName { get; set; } = string.Empty;

    /// <summary>Job description.</summary>
    public string JobDescription { get; set; } = string.Empty;

    /// <summary>Customer name.</summary>
    public string CustomerName { get; set; } = string.Empty;

    /// <summary>Production dataset name.</summary>
    public string ProductionDatasetName { get; set; } = string.Empty;

    /// <summary>Production dataset description.</summary>
    public string ProductionDatasetDescription { get; set; } = string.Empty;

    /// <summary>Material.</summary>
    public string Material { get; set; } = string.Empty;

    /// <summary>Product name.</summary>
    public string ProductName { get; set; } = string.Empty;

    /// <summary>Product description.</summary>
    public string ProductDescription { get; set; } = string.Empty;

    /// <summary>Whether the machine continues at the end of the job.</summary>
    public bool ContinueAtJobEnd { get; set; }

    /// <summary>Mould id.</summary>
    public string MouldId { get; set; } = string.Empty;

    /// <summary>Nominal parts, required.</summary>
    // SDS-JOB-02 — Nominal parts as long
    public long NominalParts { get; set; }

    /// <summary>Nominal parts per box.</summary>
    // SDS-JOB-02 — Nominal box parts as long
    public long NominalBoxParts { get; set; }

    /// <summary>Expected cycle time in seconds.</summary>
    // SDS-JOB-02 — Expected cycle time in seconds as double
    public double ExpectedCycleTime { get; set; }

    /// <summary>Number of cavities.</summary>
    // SDS-JOB-02 — Number of cavities as int
    public int NumCavities { get; set; }

    /// <summary>Send state of the job.</summary>
    // SDS-JOB-03 — Send state, time, and failure reason
    public JobSendState SendState { get; set; }

    /// <summary>UTC time of the last send, or null if never sent.</summary>
    public DateTime? SentAt { get; set; }

    /// <summary>Reason of the last failed send, or null.</summary>
    public string? SendFailureReason { get; set; }

    /// <summary>Run state of the job, set by the job queue of its device.</summary>
    // SDS-JOB-183 — Run state, NotRun for a new job
    public JobRunState RunState { get; set; }
}
