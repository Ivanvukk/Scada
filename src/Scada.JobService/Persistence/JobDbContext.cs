using Microsoft.EntityFrameworkCore;

namespace Scada.JobService.Persistence;

/// <summary>
/// EF Core context of the JobService database.
/// </summary>
// SDS-JOB-07 — Jobs set with JobConfiguration applied
internal sealed class JobDbContext(DbContextOptions<JobDbContext> options) : DbContext(options)
{
    /// <summary>Production jobs.</summary>
    public DbSet<Job> Jobs => Set<Job>();

    /// <summary>Job queues, one per device.</summary>
    // SDS-JOB-184 — Queues set with JobQueueConfiguration applied
    public DbSet<JobQueue> JobQueues => Set<JobQueue>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfiguration(new JobConfiguration()).ApplyConfiguration(new JobQueueConfiguration());
}
