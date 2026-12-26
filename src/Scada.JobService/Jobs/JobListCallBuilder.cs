using System.Globalization;
using System.Text.Json.Nodes;
using Scada.JobService.Messaging;
using Scada.JobService.Persistence;

namespace Scada.JobService.Jobs;

/// <summary>
/// Builds the SendCyclicJobList method call request that sends the jobs of one device on one day.
/// </summary>
// SDS-JOB-135 — SendCyclicJobList request of the Jobs object
internal static class JobListCallBuilder
{
    /// <summary>Browse path of the Jobs object under the Interface.</summary>
    public const string ObjectPath = EuromapNamespaces.Imm2Mes + "Jobs";

    /// <summary>BrowseName with its namespace of the method that takes the job list.</summary>
    public const string MethodName = EuromapNamespaces.GeneralTypes + "SendCyclicJobList";

    /// <summary>ISO 8601 UTC form of a DateTime input.</summary>
    private const string UtcFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    /// <summary>The OPC UA null DateTime as the device service reads it.</summary>
    private const string NullDateTime = "0001-01-01T00:00:00Z";

    /// <summary>Milliseconds per second, for the Duration of ExpectedCycleTime.</summary>
    private const double MillisecondsPerSecond = 1000;

    /// <summary>Builds the request that sends <paramref name="jobs"/> as one job list to <paramref name="interfaceName"/>.</summary>
    /// <param name="interfaceName">BrowseName of the first Interface of the device.</param>
    /// <param name="jobs">The jobs of the device on the day, in planned start order.</param>
    /// <param name="timeProvider">Clock of the request timestamp.</param>
    // SDS-JOB-135 — Object path, method, and the job array as only input
    public static MethodCallRequest Build(string interfaceName, IReadOnlyList<Job> jobs, TimeProvider timeProvider)
    {
        // SDS-JOB-136 — One element per job, in order
        var list = new JsonArray();
        foreach (var job in jobs)
        {
            list.Add(Element(job));
        }

        return new(interfaceName, ObjectPath, MethodName, [list], timeProvider.GetUtcNow().UtcDateTime);
    }

    // SDS-JOB-136 — List element fields as member names, in their order
    private static JsonObject Element(Job job) => new()
    {
        ["JobName"] = job.JobName,
        ["JobDescription"] = job.JobDescription,
        // SDS-JOB-139 — JobClassification empty
        ["JobClassification"] = string.Empty,
        ["CustomerName"] = job.CustomerName,
        ["ProductionDatasetName"] = job.ProductionDatasetName,
        ["ProductionDatasetDescription"] = job.ProductionDatasetDescription,
        // SDS-JOB-137 — Material, ProductName, ProductDescription as one-string arrays
        ["Material"] = new JsonArray(JsonValue.Create(job.Material)),
        ["ProductName"] = new JsonArray(JsonValue.Create(job.ProductName)),
        ["ProductDescription"] = new JsonArray(JsonValue.Create(job.ProductDescription)),
        // SDS-JOB-139 — JobPriority empty
        ["JobPriority"] = string.Empty,
        ["PlannedStart"] = PlannedStartUtc(job),
        // SDS-JOB-140 — PlannedProductionTime as Duration 0
        ["PlannedProductionTime"] = 0,
        // SDS-JOB-141 — LatestEnd as the null DateTime
        ["LatestEnd"] = NullDateTime,
        // SDS-JOB-137 — Integers and cycle time milliseconds as the single send
        ["NominalParts"] = job.NominalParts,
        ["NominalBoxParts"] = job.NominalBoxParts,
        ["ExpectedCycleTime"] = job.ExpectedCycleTime * MillisecondsPerSecond,
        ["MouldId"] = job.MouldId,
        ["NumCavities"] = job.NumCavities,
    };

    // SDS-JOB-138 — Planned day and start in the host zone, as UTC
    private static string PlannedStartUtc(Job job)
    {
        var local = job.PlannedDay.ToDateTime(job.PlannedStart, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, TimeZoneInfo.Local).ToString(UtcFormat, CultureInfo.InvariantCulture);
    }
}
