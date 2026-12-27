using System.Globalization;
using System.Text.Json.Nodes;
using Scada.JobService.Persistence;

namespace Scada.JobService.Contracts;

/// <summary>
/// Maps validated job request bodies to <see cref="Job"/> and jobs to <see cref="JobDto"/>.
/// </summary>
internal static class JobMapper
{
    /// <summary>Format of a planned day in requests and responses.</summary>
    public const string DayFormat = "yyyy-MM-dd";

    /// <summary>Format of a planned start time in requests and responses.</summary>
    public const string StartFormat = "HH:mm";

    /// <summary>Parses <paramref name="text"/> as a yyyy-MM-dd day.</summary>
    public static bool TryParseDay(string? text, out DateOnly day) =>
        DateOnly.TryParseExact(text, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day);

    /// <summary>Parses <paramref name="text"/> as an HH:mm time of day.</summary>
    // SDS-JOB-129 — HH:mm accepted by TimeOnly.TryParseExact
    public static bool TryParseStart(string? text, out TimeOnly start) =>
        TimeOnly.TryParseExact(text, StartFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out start);

    /// <summary>A new <see cref="Job"/> with the job data of a validated request body and send state NotSent.</summary>
    // SDS-JOB-19, SDS-JOB-20 — Missing or null optional items stored as defaults
    public static Job ToJob(JsonObject body)
    {
        TryParseDay(body[JobItems.PlannedDay]!.GetValue<string>(), out var plannedDay);
        TryParseStart(body[JobItems.PlannedStart]!.GetValue<string>(), out var plannedStart);
        return new Job
        {
            DeviceId = Guid.Parse(body[JobItems.DeviceId]!.GetValue<string>()),
            PlannedDay = plannedDay,
            PlannedStart = plannedStart,
            JobName = body[JobItems.JobName]!.GetValue<string>(),
            JobDescription = Text(body, JobItems.JobDescription),
            CustomerName = Text(body, JobItems.CustomerName),
            ProductionDatasetName = Text(body, JobItems.ProductionDatasetName),
            ProductionDatasetDescription = Text(body, JobItems.ProductionDatasetDescription),
            Material = Text(body, JobItems.Material),
            ProductName = Text(body, JobItems.ProductName),
            ProductDescription = Text(body, JobItems.ProductDescription),
            ContinueAtJobEnd = body[JobItems.ContinueAtJobEnd]?.GetValue<bool>() ?? false,
            NominalParts = body[JobItems.NominalParts]!.GetValue<long>(),
            NominalBoxParts = body[JobItems.NominalBoxParts]?.GetValue<long>() ?? 0,
            ExpectedCycleTime = body[JobItems.ExpectedCycleTime]?.GetValue<double>() ?? 0,
            MouldId = Text(body, JobItems.MouldId),
            NumCavities = body[JobItems.NumCavities]?.GetValue<int>() ?? 0,
        };
    }

    /// <summary>Copies the job data of <paramref name="source"/> onto <paramref name="target"/>. Id and send fields stay.</summary>
    // SDS-JOB-28 — Copy job data, keep send state, time, and reason
    public static void CopyJobData(Job source, Job target)
    {
        target.DeviceId = source.DeviceId;
        target.PlannedDay = source.PlannedDay;
        target.PlannedStart = source.PlannedStart;
        target.JobName = source.JobName;
        target.JobDescription = source.JobDescription;
        target.CustomerName = source.CustomerName;
        target.ProductionDatasetName = source.ProductionDatasetName;
        target.ProductionDatasetDescription = source.ProductionDatasetDescription;
        target.Material = source.Material;
        target.ProductName = source.ProductName;
        target.ProductDescription = source.ProductDescription;
        target.ContinueAtJobEnd = source.ContinueAtJobEnd;
        target.NominalParts = source.NominalParts;
        target.NominalBoxParts = source.NominalBoxParts;
        target.ExpectedCycleTime = source.ExpectedCycleTime;
        target.MouldId = source.MouldId;
        target.NumCavities = source.NumCavities;
    }

    /// <summary>The <see cref="JobDto"/> of <paramref name="job"/>.</summary>
    // SDS-JOB-21 — Job to its returned form, planned start as HH:mm
    public static JobDto ToDto(Job job) =>
        new(
            job.Id,
            job.DeviceId,
            job.PlannedDay,
            job.PlannedStart.ToString(StartFormat, CultureInfo.InvariantCulture),
            job.JobName,
            job.JobDescription,
            job.CustomerName,
            job.ProductionDatasetName,
            job.ProductionDatasetDescription,
            job.Material,
            job.ProductName,
            job.ProductDescription,
            job.ContinueAtJobEnd,
            job.NominalParts,
            job.NominalBoxParts,
            job.ExpectedCycleTime,
            job.MouldId,
            job.NumCavities,
            job.SendState,
            job.SentAt,
            job.SendFailureReason,
            job.RunState);

    // SDS-JOB-19 — Missing or null optional text stored as empty
    private static string Text(JsonObject body, string item) => body[item]?.GetValue<string>() ?? string.Empty;
}
