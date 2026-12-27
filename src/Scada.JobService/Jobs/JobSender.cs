using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Scada.JobService.Contracts;
using Scada.JobService.Devices;
using Scada.JobService.Messaging;
using Scada.JobService.Persistence;

namespace Scada.JobService.Jobs;

/// <summary>
/// Sends one stored job to its device and stores the send result.
/// </summary>
// SDS-JOB-35 — Sends one job per request scope
internal sealed class JobSender(JobDbContext db, ManagementClient managementClient, JobCallClient callClient, TimeProvider timeProvider)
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

    /// <summary>Reason of a list send to a device that has no method SendCyclicJobList.</summary>
    public const string ListNotSupportedReason = "Machine does not support job lists";

    /// <summary>Orders jobs by planned start, then ordinally by job name.</summary>
    // SDS-JOB-23, SDS-JOB-133 — Planned start, then job name ordinally
    public static int ComparePlannedOrder(Job a, Job b)
    {
        var byStart = a.PlannedStart.CompareTo(b.PlannedStart);
        return byStart != 0 ? byStart : string.CompareOrdinal(a.JobName, b.JobName);
    }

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

        var (interfaceName, failureReason) = await ResolveInterfaceAsync(managementClient, job.DeviceId, cancellationToken);
        if (interfaceName is null)
        {
            SetFailed(job, failureReason!);
        }
        else
        {
            // SDS-JOB-44 — Exactly one SetCyclicJobData call per send
            var outcome = await callClient.CallAsync(job.DeviceId, JobCallBuilder.Build(interfaceName, job, timeProvider), cancellationToken);
            Apply([job], outcome, timeProvider);
        }

        // SDS-JOB-61 — One save after the send state is set
        await db.SaveChangesAsync(cancellationToken);
        return JobMapper.ToDto(job);
    }

    /// <summary>Sends the jobs of <paramref name="day"/> as one job list per device and stores the send states.</summary>
    /// <param name="day">The planned day.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-JOB-132 — Tracked jobs of the day, one parallel send per device
    public async Task SendDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var jobs = await db.Jobs.Where(j => j.PlannedDay == day).ToListAsync(cancellationToken);
        var sends = new List<Task>();
        foreach (var device in jobs.GroupBy(j => j.DeviceId))
        {
            sends.Add(SendListAsync(device.Key, [.. device], cancellationToken));
        }

        await Task.WhenAll(sends);
        // SDS-JOB-144 — One save after every device is done
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Sends the jobs of <paramref name="day"/> of one device as one job list and stores the send states.</summary>
    /// <param name="deviceId">Id of the device.</param>
    /// <param name="day">The planned day.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of jobs of the list, and the reason when the list was not sent.</returns>
    // SDS-JOB-182 — One list of the device's jobs, empty without jobs
    public async Task<(int Count, string? FailureReason)> SendDeviceDayAsync(Guid deviceId, DateOnly day, CancellationToken cancellationToken)
    {
        var jobs = await db.Jobs.Where(j => j.PlannedDay == day && j.DeviceId == deviceId).ToListAsync(cancellationToken);
        var failureReason = await SendListAsync(deviceId, jobs, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return (jobs.Count, failureReason);
    }

    // SDS-JOB-133, SDS-JOB-134, SDS-JOB-142, SDS-JOB-164 — Checks, then one SendCyclicJobList call per device
    private async Task<string?> SendListAsync(Guid deviceId, List<Job> jobs, CancellationToken cancellationToken)
    {
        jobs.Sort(ComparePlannedOrder);
        var (interfaceName, failureReason) = await ResolveInterfaceAsync(managementClient, deviceId, cancellationToken);
        if (interfaceName is null)
        {
            SetFailed(jobs, failureReason!);
            return failureReason;
        }

        var outcome = await callClient.CallAsync(deviceId, JobListCallBuilder.Build(interfaceName, jobs, timeProvider), cancellationToken);
        // SDS-JOB-143 — UnknownMethod means the machine has no job lists
        if (outcome.Reply is { Result: MethodCallResult.Rejected, Reason: MethodCallRejectReason.UnknownMethod })
        {
            SetFailed(jobs, ListNotSupportedReason);
            return ListNotSupportedReason;
        }

        Apply(jobs, outcome, timeProvider);
        return FailureReason(outcome);
    }

    /// <summary>
    /// The first Interface name of a EUROMAP 77 device, or the reason why the device cannot take a call.
    /// </summary>
    /// <param name="managementClient">Client of the device data.</param>
    /// <param name="deviceId">Id of the device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-JOB-36, SDS-JOB-37, SDS-JOB-38 — Profile check, then the first Interface
    internal static async Task<(string? InterfaceName, string? FailureReason)> ResolveInterfaceAsync(
        ManagementClient managementClient, Guid deviceId, CancellationToken cancellationToken)
    {
        if (!await IsEuromap77DeviceAsync(managementClient, deviceId, cancellationToken))
        {
            return (null, NotEuromap77Reason);
        }

        return await FirstInterfaceNameAsync(managementClient, deviceId, cancellationToken) is { } interfaceName
            ? (interfaceName, null)
            : (null, NoInterfaceReason);
    }

    // SDS-JOB-36, SDS-JOB-37 — Euromap77 profile ignoring case, on a returned device
    private static async Task<bool> IsEuromap77DeviceAsync(ManagementClient managementClient, Guid deviceId, CancellationToken cancellationToken)
    {
        if (await managementClient.GetDeviceAsync(deviceId, cancellationToken) is not { } device)
        {
            return false;
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(device.Settings);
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

    // SDS-JOB-38 — interfaces[0].name of the Machine description from the ManagementService
    private static async Task<string?> FirstInterfaceNameAsync(ManagementClient managementClient, Guid deviceId, CancellationToken cancellationToken)
    {
        if (await managementClient.GetMachineDescriptionAsync(deviceId, cancellationToken) is not { } content)
        {
            return null;
        }

        return JsonNode.Parse(content.GetRawText()) is JsonObject description
            && description[InterfacesKey] is JsonArray { Count: > 0 } interfaces
            && interfaces[0] is JsonObject first
            && first[NameKey] is JsonValue name
            && name.TryGetValue<string>(out var interfaceName)
            ? interfaceName
            : null;
    }

    /// <summary>Sets the send state of <paramref name="jobs"/> from the outcome of their call.</summary>
    // SDS-JOB-55, SDS-JOB-56, SDS-JOB-62 — Send state from the call outcome
    internal static void Apply(IReadOnlyList<Job> jobs, JobCallOutcome outcome, TimeProvider timeProvider)
    {
        if (FailureReason(outcome) is { } reason)
        {
            SetFailed(jobs, reason);
            return;
        }

        var sentAt = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var job in jobs)
        {
            job.SendState = JobSendState.Sent;
            job.SentAt = sentAt;
            job.SendFailureReason = null;
        }
    }

    /// <summary>The reason why a call failed, or <c>null</c> for a Good reply.</summary>
    // SDS-JOB-57, SDS-JOB-58, SDS-JOB-59, SDS-JOB-198 — Reason of a call outcome
    internal static string? FailureReason(JobCallOutcome outcome) => outcome.Reply switch
    {
        null => NoReplyReason,
        { Result: MethodCallResult.ServerStatus, StatusCode: 0 } => null,
        { Result: MethodCallResult.ServerStatus, StatusCode: { } statusCode } => string.Create(CultureInfo.InvariantCulture, $"Bad status 0x{statusCode:X8}"),
        { Result: MethodCallResult.Rejected, Reason: { } reason } when Enum.IsDefined(reason) => "Rejected: " + reason.ToString(),
        { Result: MethodCallResult.OutcomeUnknown } => OutcomeUnknownReason,
        { } reply => throw new InvalidOperationException(
            $"The method call reply has result {(int)reply.Result}, statusCode {reply.StatusCode}, and reason {(int?)reply.Reason}, which the contract does not define."),
    };

    // SDS-JOB-60, SDS-JOB-134 — Send failed on every job of a send
    private static void SetFailed(IReadOnlyList<Job> jobs, string reason)
    {
        foreach (var job in jobs)
        {
            SetFailed(job, reason);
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
