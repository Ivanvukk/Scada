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

    /// <summary>When set, <see cref="Failure"/> is thrown synchronously instead of returned as a faulted task.</summary>
    public bool ThrowSynchronously { get; set; }

    public int LoadCount => Volatile.Read(ref _loadCount);

    /// <summary>Awaited by every load before it answers, honouring cancellation. Null answers at once.</summary>
    public Task? Gate { get; set; }

    /// <summary>Number of loads that ended by cancellation.</summary>
    public int CancelledCount => Volatile.Read(ref _cancelledCount);

    private int _cancelledCount;

    public Task<DeviceConfiguration> GetConfigurationAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _loadCount);
        if (ThrowSynchronously && Failure is not null)
        {
            throw Failure;
        }

        if (Gate is { } gate)
        {
            return AnswerAfterAsync(gate, cancellationToken);
        }

        return Failure is null ? Task.FromResult(Configuration) : Task.FromException<DeviceConfiguration>(Failure);
    }

    private async Task<DeviceConfiguration> AnswerAfterAsync(Task gate, CancellationToken cancellationToken)
    {
        try
        {
            await gate.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            Interlocked.Increment(ref _cancelledCount);
            throw;
        }

        return Failure is null ? Configuration : throw Failure;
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
