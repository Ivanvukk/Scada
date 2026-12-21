using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Scada.Domain.Devices;
using Scada.Domain.Tags;

namespace Scada.ManagementService.Persistence;

/// <summary>
/// EF Core mapping of <see cref="Tag"/> to the table <c>tags</c>.
/// </summary>
internal sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    /// <summary>Name of the unique index on <see cref="Tag.Name"/>.</summary>
    public const string NameIndex = "IX_tags_Name";

    /// <summary>Name of the index on <see cref="Tag.DeviceId"/>.</summary>
    public const string DeviceIdIndex = "IX_tags_DeviceId";

    private const string Timestamptz = "timestamp with time zone";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Tag> builder)
    {
        builder.ToTable("tags");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.Name).IsRequired();
        builder.Property(t => t.Description).IsRequired();
        builder.Property(t => t.Address).IsRequired();
        builder.Property(t => t.EngineeringUnit).IsRequired();
        // SDS-CFG-09 — Enums as integers, timestamps as timestamptz
        builder.Property(t => t.TagType).HasConversion<int>();
        builder.Property(t => t.DataAccess).HasConversion<int>();
        builder.Property(t => t.DataType).HasConversion<int>();
        builder.Property(t => t.CreatedAt).HasColumnType(Timestamptz);
        builder.Property(t => t.UpdatedAt).HasColumnType(Timestamptz);
        builder.Property(t => t.ArchivedAt).HasColumnType(Timestamptz);

        // SDS-CFG-08 — Runtime and alarm fields have no column
        builder.Ignore(t => t.CurrentValue);
        builder.Ignore(t => t.PreviousValue);
        builder.Ignore(t => t.Quality);
        builder.Ignore(t => t.ValueTimestamp);
        builder.Ignore(t => t.AlarmEnabled);
        builder.Ignore(t => t.HighAlarmLimit);
        builder.Ignore(t => t.LowAlarmLimit);

        // SDS-CFG-31 — Restrict foreign key to Device, no navigation
        builder.HasOne<Device>().WithMany().HasForeignKey(t => t.DeviceId).OnDelete(DeleteBehavior.Restrict);

        // SDS-CFG-32 — Unique name over all tags, no archive filter
        builder.HasIndex(t => t.Name).IsUnique().HasDatabaseName(NameIndex);

        // SDS-CFG-33 — Index on DeviceId
        builder.HasIndex(t => t.DeviceId).HasDatabaseName(DeviceIdIndex);
    }
}
