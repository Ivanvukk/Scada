using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Configuration;

namespace Scada.OpcUaDeviceService.Tests.Configuration;

public sealed class ManagementServiceConfigurationProviderTests
{
    private static readonly Guid DeviceId = Guid.Parse("6f1c2d3e-4b5a-4c6d-8e7f-90a1b2c3d4e5");
    private static readonly Guid TagId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    /// <summary>HTTP boundary fake: records each request and returns the configured response.</summary>
    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static string DocumentJson() => $$"""
        {
          "device": {
            "id": "{{DeviceId}}",
            "name": "PLC_1",
            "deviceType": {{(int)DeviceType.OpcUa}},
            "isEnabled": true,
            "reconnectPeriod": 7000,
            "authentication": {{(int)DeviceAuthentication.None}},
            "credentialId": null,
            "settings": "{\"EndpointUrl\":\"opc.tcp://plc:4840\"}",
            "unknownField": 1
          },
          "tags": [
            {
              "id": "{{TagId}}",
              "name": "T1",
              "tagType": {{(int)TagType.Output}},
              "dataType": {{(int)DataType.Int32}},
              "address": "ns=3;s=X",
              "deviceId": "{{DeviceId}}",
              "isEnabled": true,
              "updatedAt": "2026-12-14T09:30:00.125Z"
            }
          ]
        }
        """;

    private static ManagementServiceConfigurationProvider Provider(StubHandler handler, string baseUrl = "https://management.example/", string? deviceId = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Device:Id"] = deviceId ?? DeviceId.ToString() })
            .Build();
        return new ManagementServiceConfigurationProvider(new HttpClient(handler) { BaseAddress = new Uri(baseUrl) }, configuration);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.2")]
    [Trait("Requirement", "SDS-OPC-02")]
    [Trait("Requirement", "SDS-OPC-03")]
    [Trait("Requirement", "SDS-OPC-297")]
    public async Task Configuration_is_read_with_one_https_get_of_the_device_configuration_endpoint()
    {
        var handler = new StubHandler(HttpStatusCode.OK, DocumentJson());

        var configuration = await Provider(handler).GetConfigurationAsync(CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(new Uri($"https://management.example/api/devices/{DeviceId}/configuration"), request.RequestUri);
        Assert.Equal(DeviceId, configuration.Device.Id);
        Assert.Equal("PLC_1", configuration.Device.Name);
        Assert.Equal(DeviceType.OpcUa, configuration.Device.DeviceType);
        Assert.Equal(7000, configuration.Device.ReconnectPeriod);
        Assert.Equal("opc.tcp://plc:4840", DeviceSettingsSerializer.Deserialize<Scada.OpcUaDeviceService.OpcUa.OpcUaSettings>(configuration.Device).EndpointUrl);
        var tag = Assert.Single(configuration.Tags);
        Assert.Equal(TagId, tag.Id);
        Assert.Equal(TagType.Output, tag.TagType);
        Assert.Equal(DataType.Int32, tag.DataType);
        Assert.Equal(DateTimeKind.Utc, tag.UpdatedAt.Kind);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-01.2")]
    [Trait("Requirement", "SDS-OPC-02")]
    [Trait("Requirement", "SDS-OPC-296")]
    public async Task Base_url_without_https_is_refused_on_every_load_without_a_request()
    {
        var handler = new StubHandler(HttpStatusCode.OK, DocumentJson());
        var provider = Provider(handler, baseUrl: "http://management.example/");

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.GetConfigurationAsync(CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.GetConfigurationAsync(CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("https://management.example/mgmt/")]
    [InlineData("https://management.example/mgmt")]
    [Trait("Requirement", "FDS-OPC-01.2")]
    [Trait("Requirement", "SDS-OPC-02")]
    public async Task Path_prefix_of_the_base_url_is_kept(string baseUrl)
    {
        var handler = new StubHandler(HttpStatusCode.OK, DocumentJson());

        await Provider(handler, baseUrl: baseUrl).GetConfigurationAsync(CancellationToken.None);

        Assert.Equal(new Uri($"https://management.example/mgmt/api/devices/{DeviceId}/configuration"), Assert.Single(handler.Requests).RequestUri);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.7")]
    [Trait("Requirement", "SDS-OPC-295")]
    public async Task Unanswered_request_is_a_load_failure_after_5000_ms()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Device:Id"] = DeviceId.ToString() })
            .Build();
        using var client = new HttpClient(new SilentHandler())
        {
            BaseAddress = new Uri("https://management.example/"),
            Timeout = ManagementServiceConfigurationProvider.RequestTimeout
        };
        var provider = new ManagementServiceConfigurationProvider(client, configuration);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var failure = await Assert.ThrowsAsync<TaskCanceledException>(() => provider.GetConfigurationAsync(CancellationToken.None));

        Assert.Equal(TimeSpan.FromMilliseconds(5000), ManagementServiceConfigurationProvider.RequestTimeout);
        Assert.IsType<TimeoutException>(failure.InnerException);
        Assert.InRange(watch.Elapsed, TimeSpan.FromMilliseconds(4900), TimeSpan.FromMilliseconds(7000));
    }

    /// <summary>HTTP boundary fake for a ManagementService that never answers.</summary>
    private sealed class SilentHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Unreachable.");
        }
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.1")]
    [Trait("Requirement", "SDS-OPC-02")]
    public async Task Unsuccessful_status_is_a_load_failure()
    {
        var handler = new StubHandler(HttpStatusCode.ServiceUnavailable, "{}");

        await Assert.ThrowsAsync<HttpRequestException>(() => Provider(handler).GetConfigurationAsync(CancellationToken.None));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-19.1")]
    [Trait("Requirement", "SDS-OPC-02")]
    public async Task Response_without_a_device_is_a_load_failure()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{ "tags": [] }""");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Provider(handler).GetConfigurationAsync(CancellationToken.None));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-01.2")]
    [Trait("Requirement", "SDS-OPC-03")]
    public async Task Missing_device_id_is_a_load_failure_without_a_request()
    {
        var handler = new StubHandler(HttpStatusCode.OK, DocumentJson());

        await Assert.ThrowsAsync<InvalidOperationException>(() => Provider(handler, deviceId: "").GetConfigurationAsync(CancellationToken.None));

        Assert.Empty(handler.Requests);
    }
}
