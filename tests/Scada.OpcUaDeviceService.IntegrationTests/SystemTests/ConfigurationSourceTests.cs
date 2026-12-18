using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Configuration source in production: the service loads its device and tags from ManagementService over HTTPS,
/// here a stub in the test process (<see cref="ManagementServiceStub"/>).
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class ConfigurationSourceTests(RigFixture rig, ITestOutputHelper output)
{
    private const string LoadFailed = "Loading the configuration of device";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMilliseconds(5000);
    /// <summary>Time after the request timeout for the failure to be logged and Faulted entered.</summary>
    /// <remarks>Still rules out a load that waits for the stub's late answer, which comes after <see cref="StubDelay"/>.</remarks>
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(2500);

    /// <summary>Time before the request timeout for the request to reach the stub: connection and TLS set-up.</summary>
    /// <remarks>Still rules out a load that fails at once instead of on the request timeout.</remarks>
    private static readonly TimeSpan EarlyTolerance = TimeSpan.FromMilliseconds(1250);

    /// <summary>The stub answers this late, well after the request timeout plus <see cref="Tolerance"/>.</summary>
    private static readonly TimeSpan StubDelay = TimeSpan.FromSeconds(10);

    [Fact]
    [Trait("TestCase", "IT-SVC-30")]
    [Trait("Requirement", "FDS-OPC-01.2")]
    public async Task Production_loads_the_device_and_tags_from_ManagementService_over_https()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 2);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc30", Tags = tags };
        await using var stub = await ManagementServiceStub.StartAsync(device);
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));

        // The JSON file holds no Device and no Tags: only the PKI root and log levels. Device:Id comes as from Device__Id.
        await using var service = await ServiceUnderTest.StartAsync(rig, device with { IncludeDevice = false, Tags = [] }, output,
            options: ProductionOptions(stub.BaseUrl, device.DeviceId));

        await WaitForStateAsync(consumer, DeviceState.Connected);
        await WaitForValuesAsync(consumer, tags);
        await WaitForSessionAsync(client, device);
        Assert.Contains(stub.Requests, r => r.Method == "GET" && r.Path == ManagementServiceStub.ConfigurationPath(device.DeviceId));
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-31")]
    [Trait("Requirement", "FDS-OPC-01.6")]
    public async Task Production_ignores_a_Device_and_Tags_section_in_the_local_configuration()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var served = FastTags(client, 2);
        var stubDevice = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc31", Tags = [served[0]] };
        // Same Device:Id, other device name and other tag: the session name and the published tag show which source is used.
        var localDevice = stubDevice with { DeviceName = "Svc31Local", Tags = [served[1] with { Name = "LocalOnly" }] };
        var localTag = localDevice.Tags[0];
        await using var stub = await ManagementServiceStub.StartAsync(stubDevice);
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, stubDevice.DeviceId, [served[0].Id, localTag.Id]);

        await using var service = await ServiceUnderTest.StartAsync(rig, localDevice, output,
            options: ProductionOptions(stub.BaseUrl, deviceId: null));

        await WaitForStateAsync(consumer, DeviceState.Connected);
        await WaitForValuesAsync(consumer, [served[0]]);
        await WaitForSessionAsync(client, stubDevice);
        // FastUInt nodes change every 1 s: a subscribed local tag would have published by now.
        await Eventually.NeverAsync(() => consumer.Values.Any(v => v.TagId == localTag.Id), TimeSpan.FromSeconds(2),
            () => "the tag of the local Tags section publishes a value");
        Assert.False(await HasSessionAsync(client, localDevice, CancellationToken.None), "No session named after the local Device section");
        Assert.DoesNotContain(service.Logs.Entries, e => e.Properties.TryGetValue("DeviceName", out var name) && Equals(name, localDevice.DeviceName));
        Assert.Contains(stub.Requests, r => r.Path == ManagementServiceStub.ConfigurationPath(stubDevice.DeviceId));
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-32")]
    [Trait("Requirement", "FDS-OPC-19.7")]
    [Trait("Requirement", "FDS-OPC-17.23")]
    public async Task ManagementService_not_answering_within_5000_ms_is_a_failed_load()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc32" };
        await using var stub = await ManagementServiceStub.StartAsync(device, responseDelay: StubDelay);

        await using var service = await ServiceUnderTest.StartAsync(rig, device with { IncludeDevice = false }, output,
            options: ProductionOptions(stub.BaseUrl, device.DeviceId));

        await Eventually.HoldsAsync(() => FirstLoadFailure(service) is not null && service.StateChanges().Any(c => c.New == DeviceState.Faulted),
            RequestTimeout + Tolerance + Eventually.DefaultDeadline, "a failed load and Faulted");
        var requestAt = stub.Requests[0].At;
        var failure = FirstLoadFailure(service)!;
        var faultedAt = service.StateChanges().First(c => c.New == DeviceState.Faulted).At;
        // Failed on the request timeout: not before about 5000 ms, and at most 5000 ms (+ tolerance) after the request.
        Assert.InRange(failure.Timestamp - requestAt, RequestTimeout - EarlyTolerance, RequestTimeout + Tolerance);
        Assert.InRange(faultedAt - requestAt, TimeSpan.Zero, RequestTimeout + Tolerance);
        var timeout = Assert.IsType<TaskCanceledException>(failure.Exception);
        Assert.IsType<TimeoutException>(timeout.InnerException);
    }

    [Fact]
    [Trait("TestCase", "IT-SVC-33")]
    [Trait("Requirement", "FDS-OPC-01.2")]
    [Trait("Requirement", "FDS-OPC-17.23")]
    public async Task A_ManagementService_BaseUrl_that_is_not_https_is_a_failed_load_without_a_request()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Svc33" };
        await using var stub = await ManagementServiceStub.StartAsync(device);
        var plainHttp = new UriBuilder(stub.BaseUrl) { Scheme = Uri.UriSchemeHttp }.Uri;

        await using var service = await ServiceUnderTest.StartAsync(rig, device with { IncludeDevice = false }, output,
            options: ProductionOptions(plainHttp, device.DeviceId));

        await Eventually.HoldsAsync(() => FirstLoadFailure(service) is not null && service.StateChanges().Any(c => c.New == DeviceState.Faulted),
            Eventually.DefaultDeadline, "a failed load and Faulted");
        Assert.IsType<InvalidOperationException>(FirstLoadFailure(service)!.Exception);
        Assert.Empty(stub.Requests);
    }

    /// <summary>Production start options with the ManagementService base URL, and the device id where the JSON file holds none.</summary>
    private static ServiceStartOptions ProductionOptions(Uri baseUrl, Guid? deviceId)
    {
        var configuration = new Dictionary<string, string?> { ["ManagementService:BaseUrl"] = baseUrl.ToString() };
        if (deviceId is { } id)
        {
            configuration["Device:Id"] = id.ToString();
        }

        return new ServiceStartOptions { Environment = Environments.Production, ExtraConfiguration = configuration };
    }

    /// <summary>The first Error entry of a failed configuration load, or <c>null</c>.</summary>
    private static CapturedLogEntry? FirstLoadFailure(ServiceUnderTest service)
        => service.Logs.Entries.FirstOrDefault(e => e.Level == LogLevel.Error && e.Message.Contains(LoadFailed, StringComparison.Ordinal));
}
