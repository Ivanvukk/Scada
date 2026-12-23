using Scada.ManagementService.Persistence;

namespace Scada.ManagementService.Contracts;

/// <summary>
/// A production job as returned by the job endpoints. <see cref="PlannedDay"/> serializes as yyyy-MM-dd.
/// </summary>
// SDS-JOB-21 — Job data, send state, time, and failure reason
internal sealed record JobDto(
    Guid Id,
    Guid DeviceId,
    DateOnly PlannedDay,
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
    string? SendFailureReason);
