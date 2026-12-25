using Microsoft.EntityFrameworkCore;
using Scada.JobService.Contracts;
using Scada.JobService.Jobs;
using Scada.JobService.Persistence;
using Scada.JobService.Requests;

namespace Scada.JobService.Endpoints;

/// <summary>
/// Production job operations under <c>/api/jobs</c>.
/// </summary>
internal static class JobEndpoints
{
    /// <summary>Name of the query item that selects the planned day of the list.</summary>
    public const string DayItem = "day";

    /// <summary>Maps the job endpoints.</summary>
    // SDS-JOB-22 — Map the group /api/jobs
    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder app)
    {
        var jobs = app.MapGroup("/api/jobs");
        jobs.MapGet("", ListAsync);
        jobs.MapGet("/{jobId:guid}", GetAsync);
        jobs.MapPost("", CreateAsync);
        jobs.MapPut("/{jobId:guid}", UpdateAsync);
        jobs.MapDelete("/{jobId:guid}", DeleteAsync);
        jobs.MapPost("/{jobId:guid}/send", SendAsync);
        jobs.MapPost("/send-day", SendDayAsync);
        return app;
    }

    // SDS-JOB-23 — Jobs of one day, by planned start, then job name
    private static async Task<IResult> ListAsync(string? day, JobDbContext db, CancellationToken cancellationToken)
    {
        if (!JobMapper.TryParseDay(day, out var plannedDay))
        {
            return DayInvalid(day);
        }

        var jobs = await db.Jobs.AsNoTracking().Where(j => j.PlannedDay == plannedDay).ToListAsync(cancellationToken);
        jobs.Sort(JobSender.ComparePlannedOrder);
        var result = new List<JobDto>(jobs.Count);
        foreach (var job in jobs)
        {
            result.Add(JobMapper.ToDto(job));
        }

        return TypedResults.Ok(result);
    }

    // SDS-JOB-25 — One job read without tracking
    private static async Task<IResult> GetAsync(Guid jobId, JobDbContext db, CancellationToken cancellationToken)
    {
        var job = await db.Jobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        return job is null ? JobNotFound(jobId) : TypedResults.Ok(JobMapper.ToDto(job));
    }

    // SDS-JOB-26 — Validate, store as NotSent, return 201 with JobDto
    private static async Task<IResult> CreateAsync(
        HttpRequest request,
        JobDbContext db,
        JobRequestValidator validator,
        CancellationToken cancellationToken)
    {
        var body = await ConfigurationRequestReader.ReadAsync(request, cancellationToken);
        if (body is null)
        {
            return ConfigurationRequestReader.InvalidRequest();
        }

        var errors = await validator.ValidateAsync(body, cancellationToken);
        // SDS-JOB-27 — 422 before any entity changes
        if (!errors.IsEmpty)
        {
            return ConfigurationResults.Unprocessable(errors);
        }

        var job = JobMapper.ToJob(body);
        db.Jobs.Add(job);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Created($"/api/jobs/{job.Id}", JobMapper.ToDto(job));
    }

    // SDS-JOB-28 — Replace the job data, keep the send fields
    private static async Task<IResult> UpdateAsync(
        Guid jobId,
        HttpRequest request,
        JobDbContext db,
        JobRequestValidator validator,
        CancellationToken cancellationToken)
    {
        // SDS-JOB-32 — Look up the job before reading the body
        var stored = await db.Jobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (stored is null)
        {
            return JobNotFound(jobId);
        }

        var body = await ConfigurationRequestReader.ReadAsync(request, cancellationToken);
        if (body is null)
        {
            return ConfigurationRequestReader.InvalidRequest();
        }

        var errors = await validator.ValidateAsync(body, cancellationToken);
        // SDS-JOB-29 — 422 and store nothing
        if (!errors.IsEmpty)
        {
            return ConfigurationResults.Unprocessable(errors);
        }

        JobMapper.CopyJobData(JobMapper.ToJob(body), stored);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(JobMapper.ToDto(stored));
    }

    // SDS-JOB-30 — Remove the job row with one save, 204
    private static async Task<IResult> DeleteAsync(Guid jobId, JobDbContext db, CancellationToken cancellationToken)
    {
        var stored = await db.Jobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (stored is null)
        {
            return JobNotFound(jobId);
        }

        db.Jobs.Remove(stored);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    // SDS-JOB-33 — Send the job, 200 with the returned JobDto
    private static async Task<IResult> SendAsync(Guid jobId, JobSender sender, CancellationToken cancellationToken)
    {
        var sent = await sender.SendAsync(jobId, cancellationToken);
        // SDS-JOB-31 — 404 for a missing job to send
        return sent is null ? JobNotFound(jobId) : TypedResults.Ok(sent);
    }

    // SDS-JOB-130 — Send the jobs of one day, 200 with no body
    private static async Task<IResult> SendDayAsync(string? day, JobSender sender, CancellationToken cancellationToken)
    {
        if (!JobMapper.TryParseDay(day, out var plannedDay))
        {
            return DayInvalid(day);
        }

        await sender.SendDayAsync(plannedDay, cancellationToken);
        return TypedResults.Ok();
    }

    // SDS-JOB-24 — Missing or invalid day is 422 on item day
    private static IResult DayInvalid(string? day)
    {
        var errors = new ConfigurationErrors();
        errors.Add(DayItem, day is null ? JsonItemChecks.Required : JobRequestValidator.DayInvalid);
        return ConfigurationResults.Unprocessable(errors);
    }

    /// <summary>The 404 response for a missing job.</summary>
    // SDS-JOB-31 — 404 ProblemDetails titled "Job not found"
    internal static IResult JobNotFound(Guid jobId) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Job not found",
            detail: $"No job with id {jobId} exists.");
}
