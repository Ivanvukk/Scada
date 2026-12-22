using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Scada.Domain.Devices;

namespace Scada.ManagementService.Persistence;

/// <summary>
/// EF Core mapping of <see cref="MachineDescription"/> to the table <c>machine_descriptions</c>.
/// </summary>
// SDS-MD-16 — Table machine_descriptions, Content jsonb, ReportTime timestamptz
internal sealed class MachineDescriptionConfiguration : IEntityTypeConfiguration<MachineDescription>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<MachineDescription> builder)
    {
        builder.ToTable("machine_descriptions");
        // SDS-MD-15 — DeviceId is the key, so at most one per device
        builder.HasKey(m => m.DeviceId);
        builder.Property(m => m.DeviceId).ValueGeneratedNever();
        builder.Property(m => m.ReportTime).HasColumnType("timestamp with time zone");
        builder.Property(m => m.Content).IsRequired().HasColumnType("jsonb");

        // SDS-MD-18 — Restrict foreign key to Device, no navigation
        builder.HasOne<Device>().WithMany().HasForeignKey(m => m.DeviceId).OnDelete(DeleteBehavior.Restrict);
    }
}
