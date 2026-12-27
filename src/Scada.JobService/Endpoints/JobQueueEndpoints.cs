using Microsoft.EntityFrameworkCore;
using Scada.JobService.Contracts;
using Scada.JobService.Jobs;
using Scada.JobService.Persistence;

namespace Scada.JobService.Endpoints;

/// <summary>
/// Job queue operations under <c>/api/job-queues</c>.
/// </summary>
internal static class JobQueueEndpoints
{
    /// <summary>Maps the job queue endpoints.</summary>
    // SDS-JOB-186, SDS-JOB-187, SDS-JOB-188 — Map the group /api/job-queues
    public static IEndpointRouteBuilder MapJobQueueEndpoints(this IEndpointRouteBuilder app)
    {
        var queues = app.MapGroup("/api/job-queues");
        queues.MapGet("", ListAsync);
        queues.MapPut("/{deviceId:guid}", SwitchAsync);
        queues.MapPost("/{deviceId:guid}/confirm", ConfirmAsync);
        return app;
    }

    // SDS-JOB-188 — Every queue that was ever switched on
    private static async Task<IResult> ListAsync(JobDbContext db, CancellationToken ct) =>
        TypedResults.Ok((await db.JobQueues.AsNoTracking().ToListAsync(ct)).ConvertAll(JobQueueDto.From));

    // SDS-JOB-186 — On for today or off, unchanged if it already is
    private static async Task<IResult> SwitchAsync(
        Guid deviceId, JobQueueRequest body, JobDbContext db, JobQueueStepper stepper, JobQueueMemory memory, TimeProvider timeProvider, CancellationToken ct)
    {
        if (body.Enabled is not { } enabled)
        {
            return TypedResults.Problem("The item 'enabled' is required.", statusCode: StatusCodes.Status400BadRequest);
        }

        using var held = await memory.LockAsync(deviceId, ct);
        var queue = await db.JobQueues.FirstOrDefaultAsync(q => q.DeviceId == deviceId, ct);
        if (queue is null)
        {
            queue = new JobQueue { DeviceId = deviceId };
            db.JobQueues.Add(queue);
        }

        if (enabled && queue.State == JobQueueState.Off)
        {
            queue.Day = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
            queue.State = JobQueueState.On;
            queue.Reason = null;
            queue.ChangedAt = timeProvider.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
        }
        else if (!enabled && queue.State != JobQueueState.Off)
        {
            await stepper.SwitchOffAsync(queue, null, ct);
        }

        return TypedResults.Ok(JobQueueDto.From(queue));
    }

    // SDS-JOB-187 — Confirm the waiting job, 409 without one
    private static async Task<IResult> ConfirmAsync(Guid deviceId, JobDbContext db, JobQueueMemory memory, CancellationToken ct)
    {
        using var held = await memory.LockAsync(deviceId, ct);
        var queue = await db.JobQueues.FirstOrDefaultAsync(q => q.DeviceId == deviceId, ct);
        if (queue is not { State: JobQueueState.Waiting })
        {
            return TypedResults.Problem("The job queue does not wait for a confirmation.", statusCode: StatusCodes.Status409Conflict);
        }

        queue.Confirmed = true;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(JobQueueDto.From(queue));
    }
}
