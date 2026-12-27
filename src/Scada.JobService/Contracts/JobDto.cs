using Scada.JobService.Persistence;

namespace Scada.JobService.Contracts;

/// <summary>
/// A production job as returned by the job endpoints. <see cref="PlannedDay"/> serializes as yyyy-MM-dd, <see cref="PlannedStart"/> is HH:mm.
/// </summary>
// SDS-JOB-21 — Job data, send state, time, and failure reason
internal sealed record JobDto(
    Guid Id,
    Guid DeviceId,
    DateOnly PlannedDay,
    string PlannedStart,
    string JobName,
    string JobDescription,
    string CustomerName,
    string ProductionDatasetName,
    string ProductionDatasetDescription,
    string Material,
    string ProductName,
    string ProductDescription,
    bool ContinueAtJobEnd,
    long NominalParts,
    long NominalBoxParts,
    double ExpectedCycleTime,
    string MouldId,
    int NumCavities,
    JobSendState SendState,
    DateTime? SentAt,
    string? SendFailureReason,
    // SDS-JOB-183 — Run state as last member
    JobRunState RunState);
