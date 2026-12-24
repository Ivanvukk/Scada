using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Scada.ManagementService.Contracts;
using Scada.ManagementService.Messaging;
using Scada.ManagementService.Persistence;

namespace Scada.ManagementService.Jobs;

/// <summary>
/// Sends one stored job to its device and stores the send result.
/// </summary>
// SDS-JOB-35 — Sends one job per request scope
internal sealed class JobSender(ManagementDbContext db, JobCallClient callClient, TimeProvider timeProvider)
{
    /// <summary>Reason of a send to a device whose Interface profile is not EUROMAP 77.</summary>
    public const string NotEuromap77Reason = "Device is not a EUROMAP 77 device";

    /// <summary>Reason of a send to a device without a Machine description that holds an Interface.</summary>
    public const string NoInterfaceReason = "No Machine description with an Interface";

    /// <summary>Reason of a send whose device did not reply in time.</summary>
    public const string NoReplyReason = "no reply in time";

    /// <summary>Reason of a send whose outcome is unknown.</summary>
    public const string OutcomeUnknownReason = "Outcome unknown";

    private const string InterfaceProfileKey = "interfaceProfile";
    private const string Euromap77 = "Euromap77";
    private const string InterfacesKey = "interfaces";
    private const string NameKey = "name";

    /// <summary>
    /// Sends the job <paramref name="jobId"/> and returns it with its new send state, or <c>null</c> if it does not exist.
    /// </summary>
    /// <param name="jobId">Id of the job.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-JOB-35, SDS-JOB-45 — Read the tracked job once, never check its send state
    public async Task<JobDto?> SendAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await db.Jobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is null)
        {
            return null;
        }

        if (!await IsEuromap77DeviceAsync(job.DeviceId, cancellationToken))
        {
            SetFailed(job, NotEuromap77Reason);
        }
        else if (await FirstInterfaceNameAsync(job.DeviceId, cancellationToken) is not { } interfaceName)
        {
            SetFailed(job, NoInterfaceReason);
        }
        else
        {
            // SDS-JOB-44 — Exactly one SetCyclicJobData call per send
            var outcome = await callClient.CallAsync(job.DeviceId, JobCallBuilder.Build(interfaceName, job, timeProvider), cancellationToken);
            Apply(job, outcome);
        }

        // SDS-JOB-61 — One save after the send state is set
        await db.SaveChangesAsync(cancellationToken);
        return JobMapper.ToDto(job);
    }

    // SDS-JOB-36, SDS-JOB-37 — interfaceProfile equals Euromap77 ignoring case, on a non-archived device
    private async Task<bool> IsEuromap77DeviceAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        var settings = await db.Devices.AsNoTracking()
            .Where(d => d.Id == deviceId)
            .Select(d => d.Settings)
            .FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            return false;
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(settings);
        }
        catch (JsonException)
        {
            return false;
        }

        return root is JsonObject settingsObject
            && settingsObject[InterfaceProfileKey] is JsonValue profile
            && profile.TryGetValue<string>(out var profileName)
            && string.Equals(profileName, Euromap77, StringComparison.OrdinalIgnoreCase);
    }

    // SDS-JOB-38 — interfaces[0].name of the Machine description
    private async Task<string?> FirstInterfaceNameAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        var content = await db.MachineDescriptions.AsNoTracking()
            .Where(m => m.DeviceId == deviceId)
            .Select(m => m.Content)
            .FirstOrDefaultAsync(cancellationToken);
        if (content is null)
        {
            return null;
        }

        return JsonNode.Parse(content) is JsonObject description
            && description[InterfacesKey] is JsonArray { Count: > 0 } interfaces
            && interfaces[0] is JsonObject first
            && first[NameKey] is JsonValue name
            && name.TryGetValue<string>(out var interfaceName)
            ? interfaceName
            : null;
    }

    // SDS-JOB-55, SDS-JOB-56, SDS-JOB-57, SDS-JOB-58, SDS-JOB-59, SDS-JOB-62 — Send state from the call outcome
    private void Apply(Job job, JobCallOutcome outcome)
    {
        if (outcome.Reply is not { } reply)
        {
            SetFailed(job, NoReplyReason);
            return;
        }

        switch (reply.Result)
        {
            case MethodCallResult.ServerStatus when reply.StatusCode == 0:
                job.SendState = JobSendState.Sent;
                job.SentAt = timeProvider.GetUtcNow().UtcDateTime;
                job.SendFailureReason = null;
                break;
            case MethodCallResult.ServerStatus when reply.StatusCode is { } statusCode:
                SetFailed(job, string.Create(CultureInfo.InvariantCulture, $"Bad status 0x{statusCode:X8}"));
                break;
            case MethodCallResult.Rejected when reply.Reason is { } reason && Enum.IsDefined(reason):
                SetFailed(job, "Rejected: " + reason.ToString());
                break;
            case MethodCallResult.OutcomeUnknown:
                SetFailed(job, OutcomeUnknownReason);
                break;
            default:
                throw new InvalidOperationException(
                    $"The method call reply has result {(int)reply.Result}, statusCode {reply.StatusCode}, and reason {(int?)reply.Reason}, which the contract does not define.");
        }
    }

    // SDS-JOB-60 — Send failed: reason set, time dropped, job data kept
    private static void SetFailed(Job job, string reason)
    {
        job.SendState = JobSendState.SendFailed;
        job.SendFailureReason = reason;
        job.SentAt = null;
    }
}
