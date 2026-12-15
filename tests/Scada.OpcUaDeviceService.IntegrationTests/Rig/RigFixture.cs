using System.Globalization;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Testcontainers.RabbitMq;
using Testcontainers.Toxiproxy;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// The containers of the test rig on one Docker network: RabbitMQ, OPC PLC, and Toxiproxy in front of both.
/// Shared by every test of the <see cref="RigCollection"/>. Each test uses its own device id, queues, and PKI folder.
/// </summary>
public sealed class RigFixture : IAsyncLifetime
{
    /// <summary>Network alias of OPC PLC.</summary>
    public const string OpcPlcAlias = "opcplc";

    /// <summary>Network alias of RabbitMQ.</summary>
    public const string RabbitMqAlias = "rabbitmq";

    /// <summary>Network alias of Toxiproxy.</summary>
    public const string ToxiproxyAlias = "toxiproxy";

    /// <summary>Port of OPC PLC inside the network.</summary>
    public const int OpcPlcPort = 50000;

    /// <summary>Toxiproxy proxy between the service and OPC PLC.</summary>
    public const string OpcPlcProxy = "opcplc";

    /// <summary>Toxiproxy proxy between the service and RabbitMQ.</summary>
    public const string RabbitMqProxy = "rabbitmq";

    private const int OpcPlcProxyPort = ToxiproxyBuilder.FirstProxiedPort;
    private const int RabbitMqProxyPort = ToxiproxyBuilder.FirstProxiedPort + 1;
    private const string NodesFilePath = "/config/nodes.json";
    private const string OpcPlcCertificateFolder = "/app/pki/own/certs";

    private readonly string _rabbitMqUser = "scada-it";
    private readonly string _rabbitMqPassword = TestSecrets.NewPassword();
    private INetwork? _network;
    private RabbitMqContainer? _rabbitMq;
    private ToxiproxyContainer? _toxiproxy;
    private IContainer? _opcPlc;

    /// <summary>User name of OPC PLC's admin user, which may read the diagnostics of every session.</summary>
    public string OpcPlcAdminUser { get; } = "scada-it-admin";

    /// <summary>Password of <see cref="OpcPlcAdminUser"/>, generated per run.</summary>
    public string OpcPlcAdminPassword { get; } = TestSecrets.NewPassword();

    /// <summary>OPC PLC, for its log and for tests that stop it.</summary>
    public IContainer OpcPlc => _opcPlc ?? throw new InvalidOperationException("Rig not started.");

    /// <summary>Control API of Toxiproxy.</summary>
    internal ToxiproxyClient Proxies { get; private set; } = null!;

    /// <summary>Endpoint URL the service uses: OPC PLC through Toxiproxy.</summary>
    public string ServiceEndpointUrl { get; private set; } = string.Empty;

    /// <summary>Endpoint URL the test client uses: OPC PLC directly.</summary>
    public string DirectEndpointUrl { get; private set; } = string.Empty;

    /// <summary>Broker URI the service uses: RabbitMQ through Toxiproxy.</summary>
    public Uri ServiceBrokerUri { get; private set; } = null!;

    /// <summary>Broker URI the test consumer uses: RabbitMQ directly.</summary>
    public Uri DirectBrokerUri { get; private set; } = null!;

    /// <summary>DER bytes of OPC PLC's application certificate, copied into each test's trusted store.</summary>
    public byte[] OpcPlcCertificate { get; private set; } = [];

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        _network = new NetworkBuilder().Build();
        await _network.CreateAsync();

        _rabbitMq = new RabbitMqBuilder(TestImages.RabbitMq)
            .WithUsername(_rabbitMqUser)
            .WithPassword(_rabbitMqPassword)
            .WithNetwork(_network)
            .WithNetworkAliases(RabbitMqAlias)
            .Build();
        _toxiproxy = new ToxiproxyBuilder(TestImages.Toxiproxy)
            .WithNetwork(_network)
            .WithNetworkAliases(ToxiproxyAlias)
            .Build();
        await Task.WhenAll(_rabbitMq.StartAsync(), _toxiproxy.StartAsync());

        _opcPlc = BuildOpcPlc(_network);
        await _opcPlc.StartAsync();
        OpcPlcCertificate = await ReadOpcPlcCertificateAsync(_opcPlc);

        Proxies = new ToxiproxyClient(new Uri(string.Create(CultureInfo.InvariantCulture,
            $"http://{_toxiproxy.Hostname}:{_toxiproxy.GetMappedPublicPort(ToxiproxyBuilder.ToxiproxyControlPort)}")));
        await Proxies.CreateProxyAsync(OpcPlcProxy, OpcPlcProxyPort, $"{OpcPlcAlias}:{OpcPlcPort}");
        await Proxies.CreateProxyAsync(RabbitMqProxy, RabbitMqProxyPort, $"{RabbitMqAlias}:{RabbitMqBuilder.RabbitMqPort}");

        ServiceEndpointUrl = string.Create(CultureInfo.InvariantCulture,
            $"opc.tcp://{_toxiproxy.Hostname}:{_toxiproxy.GetMappedPublicPort(OpcPlcProxyPort)}");
        DirectEndpointUrl = string.Create(CultureInfo.InvariantCulture,
            $"opc.tcp://{_opcPlc.Hostname}:{_opcPlc.GetMappedPublicPort(OpcPlcPort)}");
        DirectBrokerUri = new Uri(_rabbitMq.GetConnectionString());
        ServiceBrokerUri = new UriBuilder(DirectBrokerUri)
        {
            Host = _toxiproxy.Hostname,
            Port = _toxiproxy.GetMappedPublicPort(RabbitMqProxyPort)
        }.Uri;
    }

    /// <summary>Connects a new test client to OPC PLC directly, as admin user so it may read every session's diagnostics.</summary>
    /// <remarks>The SDK retries a failed connect forever, so the connect has a deadline of 15 s.</remarks>
    internal async Task<OpcUaTestClient> ConnectTestClientAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        return await OpcUaTestClient.ConnectAsync(DirectEndpointUrl, OpcPlcAdminUser, OpcPlcAdminPassword, deadline.Token);
    }

    /// <summary>Returns the last lines of OPC PLC's container log, for the test output on failure.</summary>
    public async Task<string> OpcPlcLogTailAsync(int lines = 200)
    {
        if (_opcPlc is null)
        {
            return string.Empty;
        }

        var (stdout, stderr) = await _opcPlc.GetLogsAsync();
        var all = (stdout + stderr).Split('\n');
        return string.Join('\n', all.Skip(Math.Max(0, all.Length - lines)));
    }

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        Proxies?.Dispose();
        if (_opcPlc is not null)
        {
            await _opcPlc.DisposeAsync();
        }

        if (_toxiproxy is not null)
        {
            await _toxiproxy.DisposeAsync();
        }

        if (_rabbitMq is not null)
        {
            await _rabbitMq.DisposeAsync();
        }

        if (_network is not null)
        {
            await _network.DisposeAsync();
        }
    }

    private IContainer BuildOpcPlc(INetwork network)
    {
        var nodes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Rig", "nodes.json"));
        return new ContainerBuilder(TestImages.OpcPlc)
            .WithNetwork(network)
            .WithNetworkAliases(OpcPlcAlias)
            .WithPortBinding(OpcPlcPort, true)
            .WithResourceMapping(nodes, FilePath.Of(NodesFilePath))
            .WithCommand(
                string.Create(CultureInfo.InvariantCulture, $"--pn={OpcPlcPort}"),
                // Auto-accept the service's certificate: trust on the server side is not under test.
                "--aa",
                // Offer security mode None as well as Sign and SignAndEncrypt.
                "--ut",
                // OPC PLC advertises every --cdn name as an endpoint on port 50000. The client keeps an advertised URL whose
                // host equals the one it dialled, with port 50000, so localhost or 127.0.0.1 here would reach a server on the
                // host's port 50000 instead of the mapped port. Only names the host cannot dial are listed.
                $"--cdn={ToxiproxyAlias}",
                $"--nf={NodesFilePath}",
                "--fn=5",
                "--fr=1",
                $"--au={OpcPlcAdminUser}",
                $"--ac={OpcPlcAdminPassword}")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("PLC simulation started"))
            .Build();
    }

    private static async Task<byte[]> ReadOpcPlcCertificateAsync(IContainer opcPlc)
    {
        var listing = await opcPlc.ExecAsync(["ls", OpcPlcCertificateFolder]);
        var file = listing.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Single(name => name.EndsWith(".der", StringComparison.OrdinalIgnoreCase));
        return await opcPlc.ReadFileAsync($"{OpcPlcCertificateFolder}/{file}");
    }
}

/// <summary>
/// xUnit collection that shares one <see cref="RigFixture"/>.
/// </summary>
[CollectionDefinition(Name)]
public sealed class RigCollection : ICollectionFixture<RigFixture>
{
    /// <summary>Collection name.</summary>
    public const string Name = "Rig";
}
