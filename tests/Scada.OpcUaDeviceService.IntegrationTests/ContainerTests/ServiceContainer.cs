using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Volumes;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Xunit.Abstractions;

namespace Scada.OpcUaDeviceService.IntegrationTests.ContainerTests;

/// <summary>
/// One container of the service image on the rig network, in environment Development. The device's configuration is the
/// container's <c>appsettings.Development.json</c>, the broker URI comes from the environment variable <c>RabbitMq__Uri</c>.
/// </summary>
internal sealed class ServiceContainer : IAsyncDisposable
{
    /// <summary>Home folder of the image's <c>app</c> user, owned by it, so a named volume mounted here is writable for the service.</summary>
    public const string HomeDirectory = "/home/app";

    /// <summary><c>OpcUa:PkiRoot</c> inside the container.</summary>
    public const string PkiRoot = HomeDirectory + "/pki";

    private const string ContentRoot = "/app";
    private readonly ITestOutputHelper _output;
    private bool _disposed;

    private ServiceContainer(IContainer container, ITestOutputHelper output)
    {
        Container = container;
        _output = output;
    }

    /// <summary>The service container.</summary>
    public IContainer Container { get; }

    /// <summary>Creates and starts a service container.</summary>
    /// <param name="images">Fixture with the image and the rig.</param>
    /// <param name="device">Device configuration, written as the container's Development appsettings.</param>
    /// <param name="output">Test output, which receives the container log on dispose.</param>
    /// <param name="pkiVolume">Named volume mounted on the <c>app</c> user's home folder, which holds the PKI root. None by default.</param>
    /// <param name="hostName">Host name of the container. Docker's default by default.</param>
    public static async Task<ServiceContainer> StartAsync(ServiceImageFixture images, TestDeviceConfiguration device, ITestOutputHelper output,
        IVolume? pkiVolume = null, string? hostName = null)
    {
        byte[] appSettings;
        using (var folder = new TempDirectory())
        {
            var file = Path.Combine(folder.Path, "appsettings.Development.json");
            device.Write(file, PkiRoot);
            appSettings = await File.ReadAllBytesAsync(file);
        }

        var builder = new ContainerBuilder(images.Image)
            .WithNetwork(images.Rig.Network)
            .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
            .WithEnvironment("RabbitMq__Uri", images.Rig.NetworkBrokerUri.ToString())
            // SDS-CMP-223 — The rig's PostgreSQL as the event store, by network alias
            .WithEnvironment("ConnectionStrings__EventStore", images.Rig.NetworkStoresConnectionString)
            // SDS-CMP-223 — The rig's PostgreSQL as the alarm store, by network alias
            .WithEnvironment("ConnectionStrings__AlarmStore", images.Rig.NetworkStoresConnectionString)
            .WithResourceMapping(appSettings, FilePath.Of($"{ContentRoot}/appsettings.Development.json"));
        if (pkiVolume is not null)
        {
            builder = builder.WithVolumeMount(pkiVolume, HomeDirectory);
        }

        if (hostName is not null)
        {
            builder = builder.WithHostname(hostName);
        }

        var container = new ServiceContainer(builder.Build(), output);
        try
        {
            await container.Container.StartAsync();
        }
        catch
        {
            await container.DisposeAsync();
            throw;
        }

        return container;
    }

    /// <summary>Stops the container with <c>docker stop</c>, which sends SIGTERM and kills it after <paramref name="grace"/>.</summary>
    public Task StopAsync(TimeSpan grace) => ServiceImageFixture.RunAsync("docker",
        ["stop", "--time", ((int)grace.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture), Container.Id], grace + TimeSpan.FromSeconds(30));

    /// <summary>Returns the service's JSON console log entries, from the container's standard output.</summary>
    public async Task<IReadOnlyList<JsonElement>> LogEntriesAsync()
    {
        var (stdout, _) = await Container.GetLogsAsync();
        var entries = new List<JsonElement>();
        foreach (var line in stdout.Split('\n'))
        {
            // Testcontainers prefixes each log line with Docker's timestamp, so the entry starts at the first brace.
            var start = line.IndexOf('{', StringComparison.Ordinal);
            if (start >= 0)
            {
                try
                {
                    using var json = JsonDocument.Parse(line.AsMemory(start).Trim());
                    entries.Add(json.RootElement.Clone());
                }
                catch (JsonException)
                {
                    // Not a log entry of the JSON console formatter.
                }
            }
        }

        return entries;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            var (stdout, stderr) = await Container.GetLogsAsync();
            _output.WriteLine("----- Service container log -----");
            _output.WriteLine(stdout);
            _output.WriteLine(stderr);
        }
        catch (Exception ex)
        {
            _output.WriteLine($"(no service container log: {ex.Message})");
        }

        await Container.DisposeAsync();
    }
}
