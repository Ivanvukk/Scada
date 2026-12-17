using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Scada.Domain.Devices;

namespace Scada.ManagementService.Persistence;

/// <summary>
/// EF Core mapping of <see cref="Device"/> to the table <c>devices</c>.
/// </summary>
internal sealed class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    /// <summary>Name of the unique index on <see cref="Device.Name"/>.</summary>
    public const string NameIndex = "IX_devices_Name";

    private const string Timestamptz = "timestamp with time zone";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Device> builder)
    {
        builder.ToTable("devices");
        // SDS-CFG-14 — Id comes from the Entity constructor
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();

        builder.Property(d => d.Name).IsRequired();
        builder.Property(d => d.Description).IsRequired();
        // SDS-CFG-09 — Enums as integers, Settings as text, timestamps as timestamptz
        builder.Property(d => d.DeviceType).HasConversion<int>();
        builder.Property(d => d.Authentication).HasConversion<int>();
        builder.Property(d => d.Settings).IsRequired().HasColumnType("text");
        builder.Property(d => d.CreatedAt).HasColumnType(Timestamptz);
        builder.Property(d => d.UpdatedAt).HasColumnType(Timestamptz);
        builder.Property(d => d.ArchivedAt).HasColumnType(Timestamptz);

        // SDS-CFG-27 — Case-sensitive unique name among non-archived devices
        builder.HasIndex(d => d.Name).IsUnique().HasFilter("\"ArchivedAt\" IS NULL").HasDatabaseName(NameIndex);

        // SDS-CFG-13 — Archived devices hidden from reads and lists
        builder.HasQueryFilter(d => d.ArchivedAt == null);
    }
}
