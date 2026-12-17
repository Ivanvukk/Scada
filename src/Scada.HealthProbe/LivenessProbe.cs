using System.Globalization;

namespace Scada.HealthProbe;

/// <summary>
/// Calls the service's liveness endpoint on localhost and maps the answer to the probe's exit code.
/// </summary>
internal static class LivenessProbe
{
    /// <summary>Environment variable with the HTTP ports Kestrel listens on, set to 8080 by the ASP.NET base image.</summary>
    public const string HttpPortsVariable = "ASPNETCORE_HTTP_PORTS";

    /// <summary>HTTP port of the ASP.NET base image, used when <see cref="HttpPortsVariable"/> is not set.</summary>
    public const int DefaultHttpPort = 8080;

    /// <summary>Liveness endpoint path of the service.</summary>
    public const string LivePath = "/health/live";

    /// <summary>Body of a Healthy answer of the health check endpoint.</summary>
    public const string Healthy = "Healthy";

    /// <summary>Exit code when the service reports Healthy.</summary>
    public const int HealthyExitCode = 0;

    /// <summary>Exit code for every other answer, an error, or no answer within <see cref="Timeout"/>.</summary>
    public const int UnhealthyExitCode = 1;

    /// <summary>Time the probe waits for the answer.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Returns the liveness URI on localhost, on the first port of <paramref name="httpPorts"/>.
    /// </summary>
    /// <param name="httpPorts">Value of <see cref="HttpPortsVariable"/>, a list separated by semicolons, or null.</param>
    // SDS-OPC-339 — Liveness URI on the port the service listens on
    public static Uri LiveUri(string? httpPorts)
    {
        var port = DefaultHttpPort;
        var first = httpPorts?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        if (first is not null && int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            port = parsed;
        }

        return new Uri($"http://localhost:{port.ToString(CultureInfo.InvariantCulture)}{LivePath}");
    }

    /// <summary>
    /// Calls <paramref name="liveUri"/> and returns <see cref="HealthyExitCode"/> only when the service answers 200 with Healthy.
    /// </summary>
    /// <param name="client">HTTP client, whose timeout bounds the call.</param>
    /// <param name="liveUri">Liveness endpoint of the service.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    // SDS-OPC-339 — Exit 0 only on Healthy
    public static async Task<int> RunAsync(HttpClient client, Uri liveUri, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.GetAsync(liveUri, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return UnhealthyExitCode;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            return string.Equals(body.Trim(), Healthy, StringComparison.Ordinal) ? HealthyExitCode : UnhealthyExitCode;
        }
        catch (HttpRequestException)
        {
            return UnhealthyExitCode;
        }
        catch (OperationCanceledException)
        {
            return UnhealthyExitCode;
        }
    }
}
