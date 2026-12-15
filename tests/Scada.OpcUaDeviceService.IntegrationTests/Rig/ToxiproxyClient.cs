using System.Globalization;
using System.Net.Http.Json;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// Minimal client of the Toxiproxy HTTP API (https://github.com/Shopify/toxiproxy#http-api).
/// </summary>
internal sealed class ToxiproxyClient(Uri controlUri) : IDisposable
{
    private readonly HttpClient _http = new() { BaseAddress = controlUri };

    /// <summary>Creates a proxy that listens on <paramref name="listenPort"/> inside the container and forwards to <paramref name="upstream"/>.</summary>
    public async Task CreateProxyAsync(string name, int listenPort, string upstream, CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsJsonAsync("/proxies",
            new { name, listen = string.Create(CultureInfo.InvariantCulture, $"0.0.0.0:{listenPort}"), upstream, enabled = true },
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Enables or disables a proxy. A disabled proxy refuses new connections and resets open ones.</summary>
    public async Task SetEnabledAsync(string name, bool enabled, CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsJsonAsync($"/proxies/{name}", new { enabled }, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Adds a toxic to a proxy, for example <c>timeout</c> with attribute <c>timeout = 0</c> for server silence.</summary>
    public async Task AddToxicAsync(string proxy, string toxic, string type, string stream, IReadOnlyDictionary<string, int> attributes,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsJsonAsync($"/proxies/{proxy}/toxics",
            new { name = toxic, type, stream, toxicity = 1.0, attributes }, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Removes a toxic from a proxy.</summary>
    public async Task RemoveToxicAsync(string proxy, string toxic, CancellationToken cancellationToken = default)
    {
        using var response = await _http.DeleteAsync($"/proxies/{proxy}/toxics/{toxic}", cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <inheritdoc />
    public void Dispose() => _http.Dispose();
}
