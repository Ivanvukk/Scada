using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.ManagementService.Persistence;

namespace Scada.ManagementService.Tests.Persistence;

public sealed class TagConfigurationTests
{
    private static IEntityType TagEntity()
    {
        var options = new DbContextOptionsBuilder<ManagementDbContext>().UseNpgsql("Host=localhost").Options;
        using var context = new ManagementDbContext(options);
        return context.Model.FindEntityType(typeof(Tag))!;
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-02.9")]
    [Trait("Requirement", "FDS-CFG-02.17")]
    [Trait("Requirement", "SDS-CFG-31")]
    [Trait("Requirement", "SDS-CFG-58")]
    public void DeviceId_is_an_optional_restrict_foreign_key_to_device_without_navigation()
    {
        var tag = TagEntity();

        var foreignKey = Assert.Single(tag.GetForeignKeys());
        Assert.Equal(typeof(Device), foreignKey.PrincipalEntityType.ClrType);
        Assert.Equal(nameof(Tag.DeviceId), Assert.Single(foreignKey.Properties).Name);
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.False(foreignKey.IsRequired);
        Assert.Null(foreignKey.DependentToPrincipal);
        Assert.Null(foreignKey.PrincipalToDependent);
        Assert.True(tag.FindProperty(nameof(Tag.DeviceId))!.IsNullable);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.7")]
    [Trait("Requirement", "SDS-CFG-32")]
    public void Name_index_is_unique_without_a_filter()
    {
        var index = Assert.Single(TagEntity().GetIndexes(), i => i.GetDatabaseName() == TagConfiguration.NameIndex);

        Assert.True(index.IsUnique);
        Assert.Equal(nameof(Tag.Name), Assert.Single(index.Properties).Name);
        Assert.Null(index.GetFilter());
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-08.1")]
    [Trait("Requirement", "SDS-CFG-33")]
    public void DeviceId_has_an_index()
    {
        var index = Assert.Single(TagEntity().GetIndexes(), i => i.GetDatabaseName() == TagConfiguration.DeviceIdIndex);

        Assert.Equal(nameof(Tag.DeviceId), Assert.Single(index.Properties).Name);
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-06.2")]
    [Trait("Requirement", "SDS-CFG-08")]
    [InlineData(nameof(Tag.CurrentValue))]
    [InlineData(nameof(Tag.PreviousValue))]
    [InlineData(nameof(Tag.Quality))]
    [InlineData(nameof(Tag.ValueTimestamp))]
    [InlineData(nameof(Tag.AlarmEnabled))]
    [InlineData(nameof(Tag.HighAlarmLimit))]
    [InlineData(nameof(Tag.LowAlarmLimit))]
    public void Runtime_and_alarm_fields_have_no_column(string property)
    {
        Assert.Null(TagEntity().FindProperty(property));
    }
}
