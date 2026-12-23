using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Npgsql;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Testcontainers.Toxiproxy;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// The containers of the test rig on one Docker network: RabbitMQ, OPC PLC, Toxiproxy in front of both, and PostgreSQL for the stores.
/// Shared by every test of the <see cref="RigCollection"/>. Each test uses its own device id, queues, and PKI folder.
/// Tests that need other OPC PLC options, or that stop OPC PLC, get an own OPC PLC container with its own proxy.
/// </summary>
public sealed class RigFixture : IAsyncLifetime
{
    /// <summary>Network alias of the shared OPC PLC.</summary>
    public const string OpcPlcAlias = "opcplc";

    /// <summary>Network alias of RabbitMQ.</summary>
    public const string RabbitMqAlias = "rabbitmq";

    /// <summary>Network alias of PostgreSQL.</summary>
    public const string PostgreSqlAlias = "postgres";

    /// <summary>Network alias of Toxiproxy.</summary>
    public const string ToxiproxyAlias = "toxiproxy";

    /// <summary>
    /// Second network alias of Toxiproxy, which a service container on the rig network dials. It is in each default OPC PLC
    /// certificate but not in <c>--cdn</c>, so OPC PLC does not advertise it and the service stays on the proxy port.
    /// </summary>
    public const string ContainerProxyAlias = "proxy";

    /// <summary>Port of OPC PLC inside the network.</summary>
    public const int OpcPlcPort = 50000;

    /// <summary>Toxiproxy proxy between the service and RabbitMQ.</summary>
    public const string RabbitMqProxy = "rabbitmq";

    /// <summary>Number of load nodes <c>Load.0000</c> … <c>Load.0999</c> added to the nodes file (IT-SVC-03).</summary>
    public const int LoadNodeCount = 1000;

    // Toxiproxy's container exposes 32 proxy ports from FirstProxiedPort on.
    private const int ProxyPortCount = 32;
    private const int RabbitMqProxyPort = ToxiproxyBuilder.FirstProxiedPort;
    private const int FirstOpcPlcProxyPort = ToxiproxyBuilder.FirstProxiedPort + 1;
    private const string NodesFilePath = "/config/nodes.json";
    private const string CertificateFilePath = "/config/opcplc.der";
    private const string PrivateKeyFilePath = "/config/opcplc.pem";

    private readonly string _rabbitMqUser = "scada-it";
    private readonly string _rabbitMqPassword = TestSecrets.NewPassword();
    private readonly SemaphoreSlim _serversLock = new(1, 1);
    private INetwork? _network;
    private RabbitMqContainer? _rabbitMq;
    private ToxiproxyContainer? _toxiproxy;
    private PostgreSqlContainer? _postgreSql;
    private OpcPlcServer? _opcPlc;
    private OpcPlcServer? _noAnonymousOpcPlc;
    private byte[] _nodes = [];
    private int _servers;

    /// <summary>User name of OPC PLC's admin user, which may read the diagnostics of every session.</summary>
    public string OpcPlcAdminUser { get; } = "scada-it-admin";

    /// <summary>Password of <see cref="OpcPlcAdminUser"/>, generated per run.</summary>
    public string OpcPlcAdminPassword { get; } = TestSecrets.NewPassword();

    /// <summary>User name of OPC PLC's default user, for user name login.</summary>
    public string OpcPlcUser { get; } = "scada-it-user";

    /// <summary>Password of <see cref="OpcPlcUser"/>, generated per run.</summary>
    public string OpcPlcUserPassword { get; } = TestSecrets.NewPassword();

    /// <summary>The shared OPC PLC, with anonymous login on.</summary>
    public OpcPlcServer OpcPlc => _opcPlc ?? throw new InvalidOperationException("Rig not started.");

    /// <summary>Control API of Toxiproxy.</summary>
    internal ToxiproxyClient Proxies { get; private set; } = null!;

    /// <summary>Endpoint URL the service uses: the shared OPC PLC through Toxiproxy.</summary>
    public string ServiceEndpointUrl => OpcPlc.ServiceEndpointUrl;

    /// <summary>Broker URI the service uses: RabbitMQ through Toxiproxy.</summary>
    public Uri ServiceBrokerUri { get; private set; } = null!;

    /// <summary>Broker URI the test consumer uses: RabbitMQ directly.</summary>
    public Uri DirectBrokerUri { get; private set; } = null!;

    /// <summary>Broker URI a service container on the rig network uses: RabbitMQ directly, by its network alias.</summary>
    public Uri NetworkBrokerUri => new UriBuilder(DirectBrokerUri) { Host = RabbitMqAlias, Port = RabbitMqBuilder.RabbitMqPort }.Uri;

    /// <summary>Connection string of the event and alarm stores for the service on the host: PostgreSQL by its mapped port.</summary>
    // SDS-CMP-221 — Store connection string for host access
    public string StoresConnectionString => _postgreSql?.GetConnectionString() ?? throw new InvalidOperationException("Rig not started.");

    /// <summary>Connection string of the event and alarm stores for a service container on the rig network, by network alias.</summary>
    // SDS-CMP-221 — Store connection string for the rig network
    public string NetworkStoresConnectionString => new NpgsqlConnectionStringBuilder(StoresConnectionString)
    {
        Host = PostgreSqlAlias,
        Port = PostgreSqlBuilder.PostgreSqlPort
    }.ConnectionString;

    /// <summary>The rig's Docker network, for a service container.</summary>
    internal INetwork Network => _network ?? throw new InvalidOperationException("Rig not started.");

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        _nodes = NodesFile();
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
            .WithNetworkAliases(ToxiproxyAlias, ContainerProxyAlias)
            .Build();
        // SDS-CMP-219 — One PostgreSQL container on the rig network
        _postgreSql = new PostgreSqlBuilder(TestImages.PostgreSql)
            .WithDatabase("scada_stores")
            .WithUsername("scada-it")
            .WithPassword(TestSecrets.NewPassword())
            .WithNetwork(_network)
            .WithNetworkAliases(PostgreSqlAlias)
            .Build();
        await Task.WhenAll(_rabbitMq.StartAsync(), _toxiproxy.StartAsync(), _postgreSql.StartAsync());
        await CreateStoresAsync();

        Proxies = new ToxiproxyClient(new Uri(string.Create(CultureInfo.InvariantCulture,
            $"http://{_toxiproxy.Hostname}:{_toxiproxy.GetMappedPublicPort(ToxiproxyBuilder.ToxiproxyControlPort)}")));
        await Proxies.CreateProxyAsync(RabbitMqProxy, RabbitMqProxyPort, $"{RabbitMqAlias}:{RabbitMqBuilder.RabbitMqPort}");
        DirectBrokerUri = new Uri(_rabbitMq.GetConnectionString());
        ServiceBrokerUri = new UriBuilder(DirectBrokerUri)
        {
            Host = _toxiproxy.Hostname,
            Port = _toxiproxy.GetMappedPublicPort(RabbitMqProxyPort)
        }.Uri;

        _opcPlc = await StartServerAsync(ownedByTest: false);
    }

    /// <summary>Connects a new test client to the shared OPC PLC directly, as admin user.</summary>
    internal Task<OpcUaTestClient> ConnectTestClientAsync() => OpcPlc.ConnectTestClientAsync();

    /// <summary>Returns the OPC PLC with anonymous login off (<c>--daa</c>), started on first use and shared after that.</summary>
    internal async Task<OpcPlcServer> NoAnonymousOpcPlcAsync()
    {
        await _serversLock.WaitAsync();
        try
        {
            return _noAnonymousOpcPlc ??= await StartServerAsync(ownedByTest: false, "--daa");
        }
        finally
        {
            _serversLock.Release();
        }
    }

    /// <summary>Starts an OPC PLC that only the calling test uses, for example to stop it. The test disposes it.</summary>
    internal Task<OpcPlcServer> StartOwnOpcPlcAsync() => StartServerAsync(ownedByTest: true);

    /// <summary>Starts an OPC PLC that only the calling test uses, with a certificate made by <paramref name="certificate"/> from its host name.</summary>
    /// <param name="certificate">Makes the server certificate from the container's host name.</param>
    /// <param name="files">Further files to copy into the container, by absolute path, for example an issuer certificate.</param>
    /// <param name="extraOptions">Further OPC PLC options.</param>
    internal Task<OpcPlcServer> StartOwnOpcPlcAsync(Func<string, ServerCertificate> certificate, IReadOnlyDictionary<string, byte[]>? files = null,
        params string[] extraOptions)
        => StartServerAsync(ownedByTest: true, certificate, files ?? new Dictionary<string, byte[]>(), extraOptions);

    /// <summary>Returns the last lines of the shared OPC PLC's container log, for the test output on failure.</summary>
    public Task<string> OpcPlcLogTailAsync(int lines = 200) => _opcPlc?.LogTailAsync(lines) ?? Task.FromResult(string.Empty);

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        Proxies?.Dispose();
        foreach (var server in new[] { _opcPlc, _noAnonymousOpcPlc })
        {
            if (server is not null)
            {
                await server.Container.DisposeAsync();
            }
        }

        if (_toxiproxy is not null)
        {
            await _toxiproxy.DisposeAsync();
        }

        if (_rabbitMq is not null)
        {
            await _rabbitMq.DisposeAsync();
        }

        if (_postgreSql is not null)
        {
            await _postgreSql.DisposeAsync();
        }

        if (_network is not null)
        {
            await _network.DisposeAsync();
        }

        _serversLock.Dispose();
    }

    /// <summary>Runs the schema scripts of both stores in the one database, then adds the rig-only DEFAULT partitions.</summary>
    // SDS-CMP-220 — Store schemas and DEFAULT partitions in one database
    private async Task CreateStoresAsync()
    {
        await using var dataSource = NpgsqlDataSource.Create(StoresConnectionString);
        foreach (var script in new[] { "001-events.sql", "001-alarm-events.sql" })
        {
            await using var schema = dataSource.CreateCommand(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Schema", script)));
            await schema.ExecuteNonQueryAsync();
        }

        await using var partitions = dataSource.CreateCommand(
            "CREATE TABLE events_default PARTITION OF events DEFAULT; CREATE TABLE alarm_events_default PARTITION OF alarm_events DEFAULT;");
        await partitions.ExecuteNonQueryAsync();
    }

    private Task<OpcPlcServer> StartServerAsync(bool ownedByTest, params string[] extraOptions)
        => StartServerAsync(ownedByTest, alias => ServerCertificate.Create(alias, [ToxiproxyAlias, ContainerProxyAlias, "localhost"]), new Dictionary<string, byte[]>(),
            extraOptions);

    private async Task<OpcPlcServer> StartServerAsync(bool ownedByTest, Func<string, ServerCertificate> makeCertificate,
        IReadOnlyDictionary<string, byte[]> files, string[] extraOptions)
    {
        var index = Interlocked.Increment(ref _servers) - 1;
        if (index >= ProxyPortCount - 1)
        {
            throw new InvalidOperationException("Toxiproxy has no free proxy port left.");
        }

        var alias = index == 0 ? OpcPlcAlias : $"{OpcPlcAlias}{index}";
        // Each OPC PLC has its own host name, so its own application URI and certificate: two servers with one URI
        // but other endpoints (for example --daa) make the client's endpoint check fail.
        var certificate = makeCertificate(alias);
        var container = BuildOpcPlc(alias, certificate, files, extraOptions);
        await container.StartAsync();

        var proxyPort = FirstOpcPlcProxyPort + index;
        await Proxies.CreateProxyAsync(alias, proxyPort, $"{alias}:{OpcPlcPort}");
        var server = new OpcPlcServer(this, container, certificate.Der, alias, proxyPort,
            string.Create(CultureInfo.InvariantCulture, $"opc.tcp://{_toxiproxy!.Hostname}:{_toxiproxy.GetMappedPublicPort(proxyPort)}"),
            string.Empty, ownedByTest);
        server.RefreshDirectEndpoint();
        return server;
    }

    private IContainer BuildOpcPlc(string alias, ServerCertificate certificate, IReadOnlyDictionary<string, byte[]> files, string[] extraOptions)
    {
        var builder = new ContainerBuilder(TestImages.OpcPlc);
        foreach (var (path, content) in files)
        {
            builder = builder.WithResourceMapping(content, FilePath.Of(path));
        }

        return builder
            .WithNetwork(_network)
            .WithNetworkAliases(alias)
            // The host name sets OPC PLC's application URI, which must match the test-made certificate.
            .WithHostname(alias)
            .WithPortBinding(OpcPlcPort, true)
            .WithResourceMapping(_nodes, FilePath.Of(NodesFilePath))
            .WithResourceMapping(certificate.Der, FilePath.Of(CertificateFilePath))
            .WithResourceMapping(Encoding.ASCII.GetBytes(certificate.PrivateKeyPem), FilePath.Of(PrivateKeyFilePath))
            .WithCommand(
            [
                string.Create(CultureInfo.InvariantCulture, $"--pn={OpcPlcPort}"),
                // Auto-accept the service's certificate: trust on the server side is not under test.
                "--aa",
                // Offer security mode None as well as Sign and SignAndEncrypt.
                "--ut",
                // OPC PLC advertises every --cdn name as an endpoint on port 50000. The client keeps an advertised URL whose
                // host equals the one it dialled, with port 50000, so localhost or 127.0.0.1 here would reach a server on the
                // host's port 50000 instead of the mapped port. Only names the host cannot dial are listed.
                $"--cdn={ToxiproxyAlias}",
                // The test-made certificate also holds 127.0.0.1, the host the service dials, for its host name check.
                $"--af={CertificateFilePath}",
                $"--pk={PrivateKeyFilePath}",
                $"--nf={NodesFilePath}",
                "--fn=5",
                "--fr=1",
                $"--au={OpcPlcAdminUser}",
                $"--ac={OpcPlcAdminPassword}",
                $"--du={OpcPlcUser}",
                $"--dc={OpcPlcUserPassword}",
                .. extraOptions
            ])
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("PLC simulation started"))
            .Build();
    }

    /// <summary>The nodes file of <c>Rig/nodes.json</c>, with the load nodes for the maximum tag count added.</summary>
    private static byte[] NodesFile()
    {
        var root = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Rig", "nodes.json")))!.AsObject();
        var nodes = root["NodeList"]!.AsArray();
        for (var i = 0; i < LoadNodeCount; i++)
        {
            nodes.Add(new JsonObject
            {
                ["NodeId"] = LoadNode(i),
                ["DataType"] = "Int32",
                ["ValueRank"] = -1,
                ["AccessLevel"] = "CurrentReadOrWrite"
            });
        }

        return Encoding.UTF8.GetBytes(root.ToJsonString());
    }

    /// <summary>Returns the node name of load node <paramref name="index"/>.</summary>
    public static string LoadNode(int index) => string.Create(CultureInfo.InvariantCulture, $"Load.{index:D4}");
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
