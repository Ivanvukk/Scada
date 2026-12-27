using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Scada.JobService.Persistence;

/// <summary>
/// EF Core mapping of <see cref="Job"/> to the table <c>jobs</c>.
/// </summary>
// SDS-JOB-04, SDS-JOB-06 — Table jobs, no foreign key to devices
internal sealed class JobConfiguration : IEntityTypeConfiguration<Job>
{
    /// <summary>Name of the index on <see cref="Job.PlannedDay"/>.</summary>
    public const string PlannedDayIndex = "IX_jobs_PlannedDay";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Job> builder)
    {
        builder.ToTable("jobs");
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Id).ValueGeneratedNever();
        builder.Property(j => j.PlannedDay).HasColumnType("date");
        // SDS-JOB-126 — Required column planned_start of type time
        builder.Property(j => j.PlannedStart).HasColumnName("planned_start").HasColumnType("time").IsRequired();
        builder.Property(j => j.SentAt).HasColumnType("timestamp with time zone");
        builder.Property(j => j.SendState).HasConversion<int>();
        // SDS-JOB-183 — Run state as integer
        builder.Property(j => j.RunState).HasConversion<int>();

        // SDS-JOB-05 — Non-unique index on PlannedDay
        builder.HasIndex(j => j.PlannedDay).HasDatabaseName(PlannedDayIndex);
    }
}
