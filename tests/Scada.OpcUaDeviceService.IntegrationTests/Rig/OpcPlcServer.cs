using System.Globalization;
using DotNet.Testcontainers.Containers;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// One OPC PLC container on the rig network, with its own Toxiproxy proxy in front of it.
/// </summary>
public sealed class OpcPlcServer : IAsyncDisposable
{
    private readonly RigFixture _rig;
    private readonly bool _ownedByTest;

    internal OpcPlcServer(RigFixture rig, IContainer container, byte[] certificate, string proxyName, int proxyPort, string serviceEndpointUrl,
        string directEndpointUrl, bool ownedByTest)
    {
        Certificate = certificate;
        _rig = rig;
        Container = container;
        ProxyName = proxyName;
        ProxyPort = proxyPort;
        ServiceEndpointUrl = serviceEndpointUrl;
        DirectEndpointUrl = directEndpointUrl;
        _ownedByTest = ownedByTest;
    }

    /// <summary>The OPC PLC container, for tests that stop and start it.</summary>
    public IContainer Container { get; }

    /// <summary>DER bytes of this OPC PLC's application certificate, copied into each test's trusted store.</summary>
    public byte[] Certificate { get; }

    /// <summary>Name of the Toxiproxy proxy between the service and this OPC PLC.</summary>
    public string ProxyName { get; }

    /// <summary>Port of this OPC PLC's proxy inside the rig network.</summary>
    public int ProxyPort { get; }

    /// <summary>Endpoint URL a service container on the rig network uses: this OPC PLC through Toxiproxy's container alias.</summary>
    public string NetworkEndpointUrl => string.Create(CultureInfo.InvariantCulture, $"opc.tcp://{RigFixture.ContainerProxyAlias}:{ProxyPort}");

    /// <summary>Endpoint URL the service uses: this OPC PLC through Toxiproxy.</summary>
    public string ServiceEndpointUrl { get; }

    /// <summary>Endpoint URL the test client uses: this OPC PLC directly. It changes when the container restarts.</summary>
    public string DirectEndpointUrl { get; private set; }

    /// <summary>Connects a new test client to this OPC PLC directly, as admin user so it may read every session's diagnostics.</summary>
    /// <remarks>The SDK retries a failed connect forever, so the connect has a deadline of 15 s.</remarks>
    internal async Task<OpcUaTestClient> ConnectTestClientAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        return await OpcUaTestClient.ConnectAsync(DirectEndpointUrl, _rig.OpcPlcAdminUser, _rig.OpcPlcAdminPassword, deadline.Token);
    }

    /// <summary>Re-reads the mapped port after a container restart.</summary>
    internal void RefreshDirectEndpoint() => DirectEndpointUrl = string.Create(CultureInfo.InvariantCulture,
        $"opc.tcp://{Container.Hostname}:{Container.GetMappedPublicPort(RigFixture.OpcPlcPort)}");

    /// <summary>Returns the last lines of the container log, for the test output on failure.</summary>
    public async Task<string> LogTailAsync(int lines = 200)
    {
        try
        {
            var (stdout, stderr) = await Container.GetLogsAsync();
            var all = (stdout + stderr).Split('\n');
            return string.Join('\n', all.Skip(Math.Max(0, all.Length - lines)));
        }
        catch (Exception ex)
        {
            return $"(no OPC PLC log: {ex.Message})";
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_ownedByTest)
        {
            await Container.DisposeAsync();
        }
    }
}
