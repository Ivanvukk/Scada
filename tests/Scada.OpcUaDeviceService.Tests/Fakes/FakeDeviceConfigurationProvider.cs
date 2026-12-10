using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;
using Scada.OpcUaDeviceService.OpcUa;

namespace Scada.OpcUaDeviceService.Tests.Fakes;

/// <summary>
/// Configuration boundary fake: returns the current configuration, or throws the configured failure.
/// </summary>
internal sealed class FakeDeviceConfigurationProvider : IDeviceConfigurationProvider
{
    private int _loadCount;

    public DeviceConfiguration Configuration { get; set; } = new(ValidDevice(), [ActiveTag()]);

    public Exception? Failure { get; set; }

    public int LoadCount => Volatile.Read(ref _loadCount);

    public Task<DeviceConfiguration> GetConfigurationAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _loadCount);
        return Failure is null ? Task.FromResult(Configuration) : Task.FromException<DeviceConfiguration>(Failure);
    }

    public static Device ValidDevice(bool enabled = true, string endpointUrl = "opc.tcp://localhost:4840")
    {
        var device = new Device { Name = "PLC_1", DeviceType = DeviceType.OpcUa, IsEnabled = enabled, ReconnectPeriod = 5000 };
        DeviceSettingsSerializer.Serialize(device, new OpcUaSettings { EndpointUrl = endpointUrl });
        return device;
    }

    public static Tag ActiveTag() => new() { Id = Guid.NewGuid(), Name = "T", TagType = TagType.Input, DataType = DataType.Double };
}

/// <summary>
/// Credential boundary fake returning one fixed credential.
/// </summary>
internal sealed class FakeCredentialProvider(DeviceCredential? credential = null) : ICredentialProvider
{
    public Task<DeviceCredential?> GetCredentialAsync(Guid credentialId, CancellationToken cancellationToken)
        => Task.FromResult(credential);
}
