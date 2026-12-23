using Microsoft.EntityFrameworkCore;
using Scada.Domain.Devices;
using Scada.Domain.Tags;

namespace Scada.ManagementService.Persistence;

/// <summary>
/// EF Core context of the ManagementService database (PostgreSQL through Npgsql).
/// </summary>
// SDS-CFG-06 — Context exposing the stored devices and tags
internal sealed class ManagementDbContext(DbContextOptions<ManagementDbContext> options) : DbContext(options)
{
    /// <summary>Stored devices. Archived devices are hidden by the query filter.</summary>
    public DbSet<Device> Devices => Set<Device>();

    /// <summary>Stored tags.</summary>
    public DbSet<Tag> Tags => Set<Tag>();

    /// <summary>Stored Machine descriptions, at most one per device.</summary>
    // SDS-MD-17 — Machine descriptions of the devices
    public DbSet<MachineDescription> MachineDescriptions => Set<MachineDescription>();

    /// <summary>Stored production jobs.</summary>
    // SDS-JOB-07 — Production jobs
    public DbSet<Job> Jobs => Set<Job>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new DeviceConfiguration());
        modelBuilder.ApplyConfiguration(new TagConfiguration());
        // SDS-MD-17 — Apply the Machine description mapping
        modelBuilder.ApplyConfiguration(new MachineDescriptionConfiguration());
        // SDS-JOB-07 — Apply the job mapping
        modelBuilder.ApplyConfiguration(new JobConfiguration());
    }
}
