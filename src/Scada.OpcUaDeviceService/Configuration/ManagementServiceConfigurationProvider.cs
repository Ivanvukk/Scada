using System.Net.Http.Json;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Messaging;

namespace Scada.OpcUaDeviceService.Configuration;

/// <summary>
/// Loads the device and tag configuration from ManagementService over HTTPS.
/// </summary>
/// <param name="httpClient">Typed client with <see cref="HttpClient.BaseAddress"/> set from <c>ManagementService:BaseUrl</c>.</param>
/// <param name="configuration">Configuration holding <c>Device:Id</c>.</param>
// SDS-OPC-02 — Typed HttpClient calling the configuration endpoint over HTTPS
public sealed class ManagementServiceConfigurationProvider(HttpClient httpClient, IConfiguration configuration) : IDeviceConfigurationProvider
{
    /// <summary>
    /// Timeout of every configuration request. A timeout is a load failure.
    /// </summary>
    // SDS-OPC-295 — 5000 ms HttpClient timeout
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromMilliseconds(5000);

    /// <summary>
    /// Returns the URL of the configuration endpoint of one device, below any path prefix of the base URL.
    /// </summary>
    /// <param name="baseAddress">Absolute base URL from <c>ManagementService:BaseUrl</c>.</param>
    /// <param name="deviceId">Id of the served device.</param>
    // SDS-OPC-02 — api/devices/{id}/configuration relative to the base URL path
    internal static Uri ConfigurationUri(Uri baseAddress, Guid deviceId)
    {
        var prefix = baseAddress.AbsolutePath.EndsWith('/') ? baseAddress : new Uri(baseAddress.AbsoluteUri + "/");
        return new Uri(prefix, $"api/devices/{deviceId:D}/configuration");
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The device id or base URL is missing, or the response holds no device.</exception>
    /// <exception cref="HttpRequestException">The request failed or returned an unsuccessful status code.</exception>
    public async Task<DeviceConfiguration> GetConfigurationAsync(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(configuration[ManagementMessageConsumer.DeviceIdKey], out var deviceId))
        {
            throw new InvalidOperationException($"Config key {ManagementMessageConsumer.DeviceIdKey} holds no device id.");
        }

        // SDS-OPC-02, SDS-OPC-296 — Non-https base URL fails every load
        if (httpClient.BaseAddress is not { IsAbsoluteUri: true } baseAddress || baseAddress.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException($"{ManagementServiceOptions.SectionName}:BaseUrl must be an absolute https URL.");
        }

        // SDS-OPC-297 — Body read with MessageSerializer.Options
        var document = await httpClient.GetFromJsonAsync<ConfigurationDocument>(
            ConfigurationUri(baseAddress, deviceId), MessageSerializer.Options, cancellationToken);
        if (document?.Device is null)
        {
            throw new InvalidOperationException($"The configuration of device {deviceId} holds no device.");
        }

        return new DeviceConfiguration(document.Device, document.Tags ?? []);
    }

    /// <summary>
    /// Response body of the configuration endpoint: the device and its tags.
    /// </summary>
    /// <param name="Device">The device.</param>
    /// <param name="Tags">The device's tags.</param>
    // SDS-OPC-297 — Body { device, tags }, device.settings as JSON string
    internal sealed record ConfigurationDocument(Device? Device, List<Tag>? Tags);
}
