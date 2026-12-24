using System.Text.Json;
using System.Text.Json.Nodes;
using Scada.JobService.Contracts;
using Scada.JobService.Devices;
using static Scada.JobService.Requests.JsonItemChecks;

namespace Scada.JobService.Requests;

/// <summary>
/// Finds the configuration errors of a job create or change request.
/// </summary>
// SDS-JOB-10 — Scoped validator of a job request body
internal sealed class JobRequestValidator(ManagementClient managementClient)
{
    /// <summary>Message of a device reference that names no device of the ManagementService.</summary>
    public const string DeviceUnknown = "The device is unknown.";

    /// <summary>Message of a planned day that is not a yyyy-MM-dd date.</summary>
    public const string DayInvalid = "The item must be a yyyy-MM-dd date.";

    /// <summary>Message of a planned start that is not an HH:mm time.</summary>
    public const string StartInvalid = "The item must be an HH:mm time.";

    /// <summary>Checks every item of <paramref name="body"/> and the device reference.</summary>
    // SDS-JOB-18 — Collect the errors of all items before returning
    public async Task<ConfigurationErrors> ValidateAsync(JsonObject body, CancellationToken cancellationToken)
    {
        var errors = new ConfigurationErrors();

        // SDS-JOB-11 — Missing, null, or empty job name
        CheckString(body, JobItems.JobName, required: true, errors);
        CheckNotEmpty(body, JobItems.JobName, errors);

        // SDS-JOB-12, SDS-JOB-13 — Nominal parts required, integers of 0 or more
        CheckNonNegativeInt64(body, JobItems.NominalParts, required: true, errors);
        CheckNonNegativeInt64(body, JobItems.NominalBoxParts, required: false, errors);
        CheckNonNegativeInt32(body, JobItems.NumCavities, errors);

        // SDS-JOB-14 — Expected cycle time a number of 0 or more
        if (HasValue(body, JobItems.ExpectedCycleTime, required: false, errors, out var cycleTime)
            && !(IsKind(cycleTime, JsonValueKind.Number) && cycleTime!.AsValue().TryGetValue(out double seconds) && seconds >= 0))
        {
            errors.Add(JobItems.ExpectedCycleTime, "The item must be a number of 0 or more.");
        }

        // SDS-JOB-15 — Optional texts and continue at job end
        CheckString(body, JobItems.JobDescription, required: false, errors);
        CheckString(body, JobItems.CustomerName, required: false, errors);
        CheckString(body, JobItems.ProductionDatasetName, required: false, errors);
        CheckString(body, JobItems.ProductionDatasetDescription, required: false, errors);
        CheckString(body, JobItems.Material, required: false, errors);
        CheckString(body, JobItems.ProductName, required: false, errors);
        CheckString(body, JobItems.ProductDescription, required: false, errors);
        CheckString(body, JobItems.MouldId, required: false, errors);
        CheckBoolean(body, JobItems.ContinueAtJobEnd, errors);

        // SDS-JOB-16 — Planned day required as a yyyy-MM-dd date
        if (HasValue(body, JobItems.PlannedDay, required: true, errors, out var day)
            && !(IsKind(day, JsonValueKind.String) && JobMapper.TryParseDay(day!.GetValue<string>(), out _)))
        {
            errors.Add(JobItems.PlannedDay, DayInvalid);
        }

        // SDS-JOB-128, SDS-JOB-129 — Planned start required as an HH:mm string
        if (HasValue(body, JobItems.PlannedStart, required: true, errors, out var start)
            && !(IsKind(start, JsonValueKind.String) && JobMapper.TryParseStart(start!.GetValue<string>(), out _)))
        {
            errors.Add(JobItems.PlannedStart, StartInvalid);
        }

        await CheckDeviceAsync(body, errors, cancellationToken);
        return errors;
    }

    private async Task CheckDeviceAsync(JsonObject body, ConfigurationErrors errors, CancellationToken cancellationToken)
    {
        // SDS-JOB-16 — Device reference required
        if (!HasValue(body, JobItems.DeviceId, required: true, errors, out var node))
        {
            return;
        }

        if (!IsKind(node, JsonValueKind.String) || !Guid.TryParse(node!.GetValue<string>(), out var deviceId))
        {
            errors.Add(JobItems.DeviceId, "The item must be a GUID string.");
            return;
        }

        // SDS-JOB-17 — Device unknown when the ManagementService returns none
        if (await managementClient.GetDeviceAsync(deviceId, cancellationToken) is null)
        {
            errors.Add(JobItems.DeviceId, DeviceUnknown);
        }
    }

    // SDS-JOB-13 — JSON integer of 0 or more that fits long
    private static void CheckNonNegativeInt64(JsonObject body, string item, bool required, ConfigurationErrors errors)
    {
        if (HasValue(body, item, required, errors, out var node)
            && !(IsKind(node, JsonValueKind.Number) && node!.AsValue().TryGetValue(out long value) && value >= 0))
        {
            errors.Add(item, "The item must be a whole number of 0 or more.");
        }
    }

    // SDS-JOB-13 — JSON integer of 0 or more that fits int
    private static void CheckNonNegativeInt32(JsonObject body, string item, ConfigurationErrors errors)
    {
        if (HasValue(body, item, required: false, errors, out var node) && !(TryGetInt32(node, out var value) && value >= 0))
        {
            errors.Add(item, "The item must be a whole number of 0 or more.");
        }
    }
}
