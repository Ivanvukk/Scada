using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Scada.JobService.Persistence;

/// <summary>
/// EF Core mapping of <see cref="JobQueue"/> to the table <c>job_queues</c>.
/// </summary>
// SDS-JOB-184 — Table job_queues with the device id as key
internal sealed class JobQueueConfiguration : IEntityTypeConfiguration<JobQueue>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<JobQueue> builder)
    {
        builder.ToTable("job_queues");
        builder.HasKey(q => q.DeviceId);
        builder.Property(q => q.DeviceId).ValueGeneratedNever();
        builder.Property(q => q.Day).HasColumnType("date");
        builder.Property(q => q.State).HasConversion<int>();
        builder.Property(q => q.StartedAt).HasColumnType("timestamp with time zone");
        builder.Property(q => q.ChangedAt).HasColumnType("timestamp with time zone");
    }
}
