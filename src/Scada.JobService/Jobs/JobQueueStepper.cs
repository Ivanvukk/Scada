using Microsoft.EntityFrameworkCore;
using Scada.JobService.Messaging;
using Scada.JobService.Persistence;

namespace Scada.JobService.Jobs;

/// <summary>
/// Runs one step of a job queue: follows its current job, or starts the next one. The caller holds the lock of the device.
/// </summary>
internal sealed class JobQueueStepper(
    JobDbContext db, MachineJobReader reader, JobCallClient callClient, TimeProvider timeProvider)
{
    /// <summary>JobStatus JOB_IN_PRODUCTION of OPC 40083.</summary>
    public const int InProduction = 6;

    /// <summary>JobStatus JOB_FINISHED of OPC 40083.</summary>
    public const int JobFinished = 8;

    /// <summary>Time a machine may take to report a started job in production.</summary>
    // SDS-JOB-199 — 30 s until the started job is in production
    public static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Reason of a queue that ran every job.</summary>
    public const string AllDoneReason = "All jobs of the day are done";

    /// <summary>Reason of a queue whose day has passed.</summary>
    public const string DayOverReason = "The day is over";

    /// <summary>Reason of a queue whose job was deleted.</summary>
    public const string JobDeletedReason = "The running job was deleted";

    /// <summary>Reason of a start that the machine did not follow.</summary>
    public const string NotStartedReason = "The machine did not report the job in production within 30 s";

    // SDS-JOB-199 — Status texts of OPC 40083, index is the value
    private static readonly string[] StatusTexts =
    [
        "Other", "Transferred, assigned", "Set-up active", "Set-up interrupted", "Set-up finished", "Start-up active", "Job in production",
        "Job interrupted", "Job finished", "Tear-down active", "Tear-down interrupted", "Tear-down finished",
    ];

    /// <summary>Runs one step of the queue of <paramref name="deviceId"/>.</summary>
    /// <returns>The failure of the read of the machine status, or null.</returns>
    // SDS-JOB-194 — Current job first, then take over or start
    public async Task<Exception?> StepAsync(Guid deviceId, CancellationToken ct)
    {
        var queue = await db.JobQueues.FirstOrDefaultAsync(q => q.DeviceId == deviceId, ct);
        if (queue is null || queue.State == JobQueueState.Off)
        {
            return null;
        }

        var (machine, failureReason, unavailable) = await reader.ReadAsync(deviceId, ct);
        if (failureReason is not null)
        {
            await SwitchOffAsync(queue, failureReason, ct);
            return null;
        }

        if (machine is null)
        {
            return unavailable;
        }

        if (queue.CurrentJobId is not null)
        {
            await FollowAsync(queue, machine, ct);
        }

        if (queue is { State: not JobQueueState.Off, CurrentJobId: null })
        {
            if (machine.Status == JobFinished)
            {
                await StartNextAsync(queue, machine, ct);
            }
            else
            {
                await TakeOverAsync(queue, machine, ct);
            }
        }

        return null;
    }

    /// <summary>Switches <paramref name="queue"/> off and saves it with the run state of its current job.</summary>
    /// <param name="queue">The queue.</param>
    /// <param name="reason">Why it is switched off, or null when the user did it.</param>
    /// <param name="ct">Cancellation token.</param>
    // SDS-JOB-199 — Clear the jobs, Stopped or NotRun for the current one
    public async Task SwitchOffAsync(JobQueue queue, string? reason, CancellationToken ct)
    {
        if (await CurrentJobAsync(queue, ct) is { } job)
        {
            // SDS-JOB-186 — Off by the user makes a starting job Stopped
            job.RunState = job.RunState == JobRunState.Starting && reason is not null ? JobRunState.NotRun : JobRunState.Stopped;
        }

        queue.State = JobQueueState.Off;
        queue.Reason = reason;
        queue.CurrentJobId = null;
        queue.NextJobId = null;
        queue.Confirmed = false;
        queue.StartedAt = null;
        await SaveAsync(queue, ct);
    }

    // SDS-JOB-194, SDS-JOB-199 — Current job against the reported name and status
    private async Task FollowAsync(JobQueue queue, MachineJob machine, CancellationToken ct)
    {
        if (await CurrentJobAsync(queue, ct) is not { } job)
        {
            await SwitchOffAsync(queue, JobDeletedReason, ct);
            return;
        }

        if (job.RunState == JobRunState.Starting)
        {
            if (machine.Status == InProduction && machine.JobName == job.JobName)
            {
                job.RunState = JobRunState.Running;
                await SaveAsync(queue, ct);
            }
            else if (timeProvider.GetUtcNow().UtcDateTime - queue.StartedAt > StartTimeout)
            {
                await SwitchOffAsync(queue, NotStartedReason, ct);
            }

            return;
        }

        if (machine.JobName != job.JobName)
        {
            await SwitchOffAsync(queue, $"The machine runs another job: {machine.JobName}", ct);
        }
        else if (machine.Status == JobFinished)
        {
            job.RunState = JobRunState.Finished;
            queue.CurrentJobId = null;
            queue.StartedAt = null;
            await SaveAsync(queue, ct);
        }
        else if (machine.Status != InProduction)
        {
            await SwitchOffAsync(queue, $"The machine reports the status {StatusText(machine.Status)}", ct);
        }
    }

    // SDS-JOB-194 — Job of the day that the machine already produces
    private async Task TakeOverAsync(JobQueue queue, MachineJob machine, CancellationToken ct)
    {
        var job = machine.Status == InProduction
            ? await FirstJobAsync(queue, j => j.JobName == machine.JobName && j.RunState is JobRunState.NotRun or JobRunState.Stopped, ct)
            : null;
        if (job is not null)
        {
            job.RunState = JobRunState.Running;
            queue.CurrentJobId = job.Id;
        }

        if (job is not null || queue.State == JobQueueState.Waiting)
        {
            SetOn(queue);
            await SaveAsync(queue, ct);
        }
    }

    // SDS-JOB-195, SDS-JOB-196 — Checks, saved as Starting, then the calls
    private async Task StartNextAsync(JobQueue queue, MachineJob machine, CancellationToken ct)
    {
        if (DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime) != queue.Day)
        {
            await SwitchOffAsync(queue, DayOverReason, ct);
            return;
        }

        if (await FirstJobAsync(queue, j => j.RunState == JobRunState.NotRun, ct) is not { } job)
        {
            await SwitchOffAsync(queue, AllDoneReason, ct);
            return;
        }

        var confirmed = queue.Confirmed && queue.NextJobId == job.Id;
        if (!confirmed && (job.MouldId != machine.MouldId || job.ProductionDatasetName != machine.Recipe))
        {
            await WaitForUserAsync(queue, job, machine, ct);
            return;
        }

        SetOn(queue);
        job.RunState = JobRunState.Starting;
        queue.CurrentJobId = job.Id;
        queue.StartedAt = timeProvider.GetUtcNow().UtcDateTime;
        await SaveAsync(queue, ct);

        if (await StartAsync(queue.DeviceId, machine.InterfaceName, job, ct) is { } failureReason)
        {
            await SwitchOffAsync(queue, failureReason, ct);
            return;
        }

        queue.StartedAt = timeProvider.GetUtcNow().UtcDateTime;
        await SaveAsync(queue, ct);
    }

    // SDS-JOB-195 — Wait once per job and difference
    private async Task WaitForUserAsync(JobQueue queue, Job job, MachineJob machine, CancellationToken ct)
    {
        var reason = $"{job.JobName} needs mould \"{job.MouldId}\" and recipe \"{job.ProductionDatasetName}\", "
            + $"the machine has mould \"{machine.MouldId}\" and recipe \"{machine.Recipe}\"";
        if (queue.State == JobQueueState.Waiting && queue.NextJobId == job.Id && queue.Reason == reason)
        {
            return;
        }

        queue.State = JobQueueState.Waiting;
        queue.Reason = reason;
        queue.NextJobId = job.Id;
        queue.Confirmed = false;
        await SaveAsync(queue, ct);
    }

    // SDS-JOB-197, SDS-JOB-198 — Three calls, each only after a Good reply
    private async Task<string?> StartAsync(Guid deviceId, string interfaceName, Job job, CancellationToken ct)
    {
        var data = JobCallBuilder.BuildActive(interfaceName, job, timeProvider);
        var outcome = await callClient.CallAsync(deviceId, data, ct);
        JobSender.Apply([job], outcome, timeProvider);
        await db.SaveChangesAsync(ct);
        if (JobSender.FailureReason(outcome) is { } dataFailure)
        {
            return $"{data.MethodName} failed: {dataFailure}";
        }

        foreach (var method in (string[])[JobCallBuilder.ResetJobCounters, JobCallBuilder.StartJob])
        {
            outcome = await callClient.CallAsync(deviceId, JobCallBuilder.BuildAction(interfaceName, method, timeProvider), ct);
            if (JobSender.FailureReason(outcome) is { } failure)
            {
                return $"{method} failed: {failure}";
            }
        }

        return null;
    }

    private async Task<Job?> CurrentJobAsync(JobQueue queue, CancellationToken ct) =>
        queue.CurrentJobId is { } id ? await db.Jobs.FirstOrDefaultAsync(j => j.Id == id, ct) : null;

    // SDS-JOB-195 — Jobs of the device and day in planned order
    private async Task<Job?> FirstJobAsync(JobQueue queue, Func<Job, bool> filter, CancellationToken ct)
    {
        var jobs = await db.Jobs.Where(j => j.DeviceId == queue.DeviceId && j.PlannedDay == queue.Day).ToListAsync(ct);
        jobs.Sort(JobSender.ComparePlannedOrder);
        return jobs.FirstOrDefault(filter);
    }

    private static void SetOn(JobQueue queue)
    {
        queue.State = JobQueueState.On;
        queue.Reason = null;
        queue.NextJobId = null;
        queue.Confirmed = false;
    }

    private static string StatusText(int status) =>
        status >= 0 && status < StatusTexts.Length ? StatusTexts[status] : $"{status}";

    // SDS-JOB-184 — Every visible change sets ChangedAt
    private async Task SaveAsync(JobQueue queue, CancellationToken ct)
    {
        queue.ChangedAt = timeProvider.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }
}
