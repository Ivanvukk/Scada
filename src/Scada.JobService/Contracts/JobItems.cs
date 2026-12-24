namespace Scada.JobService.Contracts;

/// <summary>
/// JSON item names of a job create or change request, the camelCase names of the <see cref="JobDto"/> properties.
/// </summary>
// SDS-JOB-09 — camelCase item names of a job request
internal static class JobItems
{
    /// <summary>Device reference.</summary>
    public const string DeviceId = "deviceId";

    /// <summary>Planned day as yyyy-MM-dd.</summary>
    public const string PlannedDay = "plannedDay";

    /// <summary>Planned start time as HH:mm.</summary>
    public const string PlannedStart = "plannedStart";

    /// <summary>Job name.</summary>
    public const string JobName = "jobName";

    /// <summary>Job description.</summary>
    public const string JobDescription = "jobDescription";

    /// <summary>Customer name.</summary>
    public const string CustomerName = "customerName";

    /// <summary>Production dataset name.</summary>
    public const string ProductionDatasetName = "productionDatasetName";

    /// <summary>Production dataset description.</summary>
    public const string ProductionDatasetDescription = "productionDatasetDescription";

    /// <summary>Material.</summary>
    public const string Material = "material";

    /// <summary>Product name.</summary>
    public const string ProductName = "productName";

    /// <summary>Product description.</summary>
    public const string ProductDescription = "productDescription";

    /// <summary>Continue at job end flag.</summary>
    public const string ContinueAtJobEnd = "continueAtJobEnd";

    /// <summary>Nominal parts.</summary>
    public const string NominalParts = "nominalParts";

    /// <summary>Nominal box parts.</summary>
    public const string NominalBoxParts = "nominalBoxParts";

    /// <summary>Expected cycle time in seconds.</summary>
    public const string ExpectedCycleTime = "expectedCycleTime";

    /// <summary>Mould id.</summary>
    public const string MouldId = "mouldId";

    /// <summary>Number of cavities.</summary>
    public const string NumCavities = "numCavities";
}
