using Microsoft.EntityFrameworkCore;
using Scada.Domain.Devices;

namespace Scada.ManagementService.Persistence;

/// <summary>
/// EF Core context of the ManagementService database (PostgreSQL through Npgsql).
/// </summary>
// SDS-CFG-06 — Context exposing the stored devices
internal sealed class ManagementDbContext(DbContextOptions<ManagementDbContext> options) : DbContext(options)
{
    /// <summary>Stored devices. Archived devices are hidden by the query filter.</summary>
    public DbSet<Device> Devices => Set<Device>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new DeviceConfiguration());
    }
}
