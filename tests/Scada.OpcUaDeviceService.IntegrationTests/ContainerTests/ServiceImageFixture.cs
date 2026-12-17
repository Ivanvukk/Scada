using System.Diagnostics;
using System.Globalization;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;

namespace Scada.OpcUaDeviceService.IntegrationTests.ContainerTests;

/// <summary>
/// Builds the service's container image once per test run with <c>dotnet publish /t:PublishContainer</c>, under a tag of its own,
/// and starts a test rig for the container tests. It removes the image at the end. When Docker is not available it does nothing,
/// and every <see cref="ContainerFactAttribute"/> test is skipped with the reason.
/// </summary>
public sealed class ServiceImageFixture : IAsyncLifetime
{
    /// <summary>Repository of the image, as the csproj sets it.</summary>
    public const string Repository = "scada/opcua-device-service";

    private static readonly TimeSpan BuildTimeout = TimeSpan.FromMinutes(10);
    private RigFixture? _rig;

    /// <summary>Image tag of this run.</summary>
    public string Tag { get; } = $"it-{Guid.NewGuid():N}"[..15];

    /// <summary>Full image name of this run.</summary>
    public string Image => $"{Repository}:{Tag}";

    /// <summary>Time the image build took.</summary>
    public TimeSpan BuildTime { get; private set; }

    /// <summary>Size of the image in bytes, as Docker reports it.</summary>
    public long ImageSize { get; private set; }

    /// <summary>The test rig of the container tests.</summary>
    public RigFixture Rig => _rig ?? throw new InvalidOperationException("The rig is not started.");

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        if (DockerAvailability.UnavailableReason is not null)
        {
            return;
        }

        var project = Path.Combine(RepositoryRoot(), "src", "Scada.OpcUaDeviceService", "Scada.OpcUaDeviceService.csproj");
        var watch = Stopwatch.StartNew();
        await RunAsync("dotnet",
            ["publish", project, "-c", "Release", "-t:PublishContainer", $"-p:ContainerImageTag={Tag}", "-nodeReuse:false", "--nologo"],
            BuildTimeout);
        BuildTime = watch.Elapsed;
        var size = await RunAsync("docker", ["image", "inspect", "--format", "{{.Size}}", Image], TimeSpan.FromSeconds(30));
        ImageSize = long.Parse(size.Trim(), CultureInfo.InvariantCulture);

        _rig = new RigFixture();
        await _rig.InitializeAsync();
    }

    /// <summary>A line for the test output with the image's build time and size.</summary>
    public string Summary() => string.Create(CultureInfo.InvariantCulture,
        $"Image {Image}: built in {BuildTime.TotalSeconds:F1} s, {ImageSize / 1_000_000.0:F1} MB");

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        if (_rig is not null)
        {
            await _rig.DisposeAsync();
        }

        if (ImageSize > 0)
        {
            await RunAsync("docker", ["image", "rm", "--force", Image], TimeSpan.FromSeconds(60));
        }
    }

    /// <summary>Runs a command to its end and returns its standard output. It throws with the output tail when the exit code is not 0.</summary>
    internal static async Task<string> RunAsync(string fileName, IEnumerable<string> arguments, TimeSpan timeout)
    {
        var start = new ProcessStartInfo(fileName, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = RepositoryRoot()
        };
        // The test host's MSBuild settings must not leak into a child dotnet process.
        foreach (var name in new[] { "MSBuildExtensionsPath", "MSBuildSDKsPath", "MSBUILD_EXE_PATH" })
        {
            start.Environment.Remove(name);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{fileName} did not start.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var deadline = new CancellationTokenSource(timeout);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{fileName} {string.Join(' ', arguments)} did not end within {timeout}.");
        }

        var output = await stdout;
        if (process.ExitCode != 0)
        {
            var all = (output + await stderr).Split('\n');
            throw new InvalidOperationException(
                $"{fileName} {string.Join(' ', arguments)} exited with {process.ExitCode}:\n{string.Join('\n', all.Skip(Math.Max(0, all.Length - 40)))}");
        }

        return output;
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "src", "Scada.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The repository root with src/Scada.sln was not found above the test output.");
    }
}

/// <summary>
/// xUnit collection of the container tests, which share one <see cref="ServiceImageFixture"/>.
/// </summary>
[CollectionDefinition(Name)]
public sealed class ContainerCollection : ICollectionFixture<ServiceImageFixture>
{
    /// <summary>Collection name.</summary>
    public const string Name = "Container";
}
