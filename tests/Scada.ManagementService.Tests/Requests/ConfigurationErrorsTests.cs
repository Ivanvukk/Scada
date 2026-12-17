using Scada.ManagementService.Requests;

namespace Scada.ManagementService.Tests.Requests;

public sealed class ConfigurationErrorsTests
{
    [Fact]
    [Trait("Requirement", "FDS-CFG-05.1")]
    [Trait("Requirement", "FDS-CFG-05.3")]
    [Trait("Requirement", "SDS-CFG-23")]
    public void Every_error_is_kept_under_its_item_name()
    {
        var errors = new ConfigurationErrors();
        Assert.True(errors.IsEmpty);

        errors.Add("name", "first");
        errors.Add("name", "second");
        errors.Add("settings", "third");

        Assert.False(errors.IsEmpty);
        var result = errors.ToDictionary();
        Assert.Equal(["first", "second"], result["name"]);
        Assert.Equal(["third"], result["settings"]);
        Assert.Equal(2, result.Count);
    }
}
