using System.Diagnostics;

namespace Scada.OpcUaDeviceService.IntegrationTests.ContainerTests;

/// <summary>
/// Whether a Docker daemon answers, probed once per test process with <c>docker info</c>.
/// </summary>
internal static class DockerAvailability
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(15);
    private static readonly Lazy<string?> Reason = new(Probe);

    /// <summary>Why the container tests cannot run, or null when Docker is available.</summary>
    public static string? UnavailableReason => Reason.Value;

    private static string? Probe()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("docker", ["info", "--format", "{{.ServerVersion}}"])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (process is null)
            {
                return "Docker is not available: the docker CLI did not start.";
            }

            if (!process.WaitForExit(ProbeTimeout))
            {
                process.Kill(entireProcessTree: true);
                return $"Docker is not available: docker info did not answer within {ProbeTimeout.TotalSeconds} s.";
            }

            return process.ExitCode == 0
                ? null
                : $"Docker is not available: docker info exited with {process.ExitCode}: {process.StandardError.ReadToEnd().Trim()}";
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return $"Docker is not available: {ex.Message}";
        }
    }
}

/// <summary>
/// A fact of the container tests, skipped with the reason when Docker is not available.
/// </summary>
public sealed class ContainerFactAttribute : FactAttribute
{
    /// <summary>Sets <see cref="FactAttribute.Skip"/> when Docker is not available.</summary>
    public ContainerFactAttribute()
    {
        if (DockerAvailability.UnavailableReason is { } reason)
        {
            Skip = reason;
        }
    }
}
