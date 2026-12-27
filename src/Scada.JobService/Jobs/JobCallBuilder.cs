using System.Text.Json.Nodes;
using Scada.JobService.Messaging;
using Scada.JobService.Persistence;

namespace Scada.JobService.Jobs;

/// <summary>
/// Builds the SetCyclicJobData method call request that sends a job to its device.
/// </summary>
// SDS-JOB-39 — SetCyclicJobData request of Jobs/JobInPreparation
internal static class JobCallBuilder
{
    /// <summary>Browse path of the JobInPreparation object under the Interface.</summary>
    public const string ObjectPath = EuromapNamespaces.Imm2Mes + "Jobs/" + EuromapNamespaces.GeneralTypes + "JobInPreparation";

    /// <summary>BrowseName of the method that takes the job data.</summary>
    public const string MethodName = "SetCyclicJobData";

    /// <summary>Browse path of the ActiveJobValues object under the Interface.</summary>
    // SDS-JOB-197 — Object of ResetJobCounters and StartJob
    public const string ActiveJobValuesPath = EuromapNamespaces.Imm2Mes + "Jobs/" + EuromapNamespaces.GeneralTypes + "ActiveJobValues";

    /// <summary>BrowseName of the method that sets the counters of the active job to 0.</summary>
    public const string ResetJobCounters = "ResetJobCounters";

    /// <summary>BrowseName of the method that starts the active job.</summary>
    public const string StartJob = "StartJob";

    private const string ActiveJobPath = EuromapNamespaces.Imm2Mes + "Jobs/" + EuromapNamespaces.GeneralTypes + "ActiveJob";

    /// <summary>Milliseconds per second, for the Duration of ExpectedCycleTime.</summary>
    private const double MillisecondsPerSecond = 1000;

    /// <summary>Builds the request that sends the job data of <paramref name="job"/> to <paramref name="interfaceName"/>.</summary>
    /// <param name="interfaceName">BrowseName of the first Interface of the device.</param>
    /// <param name="job">The job as read at the start of the send.</param>
    /// <param name="timeProvider">Clock of the request timestamp.</param>
    // SDS-JOB-39 — Interface, object path, method, and request timestamp
    public static MethodCallRequest Build(string interfaceName, Job job, TimeProvider timeProvider) =>
        new(interfaceName, ObjectPath, MethodName, Inputs(job), timeProvider.GetUtcNow().UtcDateTime);

    /// <summary>Builds the request that writes the job data of <paramref name="job"/> to the active job.</summary>
    // SDS-JOB-197 — SetCyclicJobData of Jobs/ActiveJob
    public static MethodCallRequest BuildActive(string interfaceName, Job job, TimeProvider timeProvider) =>
        new(interfaceName, ActiveJobPath, MethodName, Inputs(job), timeProvider.GetUtcNow().UtcDateTime);

    /// <summary>Builds the request that calls <paramref name="methodName"/> without inputs on the ActiveJobValues object.</summary>
    // SDS-JOB-197 — ResetJobCounters or StartJob without inputs
    public static MethodCallRequest BuildAction(string interfaceName, string methodName, TimeProvider timeProvider) =>
        new(interfaceName, ActiveJobValuesPath, methodName, [], timeProvider.GetUtcNow().UtcDateTime);

    // SDS-JOB-40 — The 14 inputs in SetCyclicJobData order
    private static JsonNode?[] Inputs(Job job) =>
    [
        JsonValue.Create(job.JobName),
        JsonValue.Create(job.JobDescription),
        JsonValue.Create(job.CustomerName),
        JsonValue.Create(job.ProductionDatasetName),
        JsonValue.Create(job.ProductionDatasetDescription),
        // SDS-JOB-41 — Material, ProductName, ProductDescription as one-string arrays
        new JsonArray(JsonValue.Create(job.Material)),
        new JsonArray(JsonValue.Create(job.ProductName)),
        new JsonArray(JsonValue.Create(job.ProductDescription)),
        // SDS-JOB-42 — Boolean and integer inputs
        JsonValue.Create(job.ContinueAtJobEnd),
        JsonValue.Create(job.NominalParts),
        JsonValue.Create(job.NominalBoxParts),
        // SDS-JOB-43 — ExpectedCycleTime as Duration milliseconds
        JsonValue.Create(job.ExpectedCycleTime * MillisecondsPerSecond),
        JsonValue.Create(job.MouldId),
        JsonValue.Create(job.NumCavities),
    ];
}
