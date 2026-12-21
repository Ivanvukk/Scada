using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Hosting;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.OpcUa.Euromap;
using Opc.Ua.Client.Subscriptions;

namespace Scada.OpcUaDeviceService.IntegrationTests.OpcUa;

/// <summary>
/// Tier 1 cases of the OPC UA integration test plan (IT-OPC-31, 32, 33, 35): <see cref="OpcUaConnection"/> against OPC PLC,
/// checked on the values the client SDK holds, because OPC PLC does not expose them per monitored item.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "Integration")]
public sealed class OpcUaConnectionIntegrationTests(RigFixture rig)
{
    [Fact]
    [Trait("TestCase", "IT-OPC-31")]
    [Trait("Requirement", "FDS-OPC-10.2")]
    [Trait("Requirement", "FDS-OPC-10.3")]
    [Trait("Requirement", "SDS-OPC-67")]
    [Trait("Requirement", "SDS-OPC-68")]
    [Trait("Requirement", "SDS-OPC-158")]
    public async Task Subscription_has_the_publishing_interval_and_each_item_samples_at_its_scan_rate()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = new[] { Tag(client, "Scalar.Int32", 100), Tag(client, "Scalar.Double", 250), Tag(client, "Scalar.Float", 1000) };
        await using var connection = await ConnectAsync(new OpcUaSettings { PublishingInterval = 100 }, tags);

        var subscription = await CreatedSubscriptionAsync(connection, tags.Length);

        Assert.Equal(TimeSpan.FromMilliseconds(100), subscription.CurrentPublishingInterval);
        foreach (var tag in tags)
        {
            Assert.Equal(TimeSpan.FromMilliseconds(tag.ScanRate), Item(subscription, tag).CurrentSamplingInterval);
        }
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-32")]
    [Trait("Requirement", "FDS-OPC-10.8")]
    [Trait("Requirement", "SDS-OPC-258")]
    public async Task Configured_queue_size_is_set_on_every_monitored_item()
    {
        // The discard policy (FDS-OPC-10.9) has no revised value in the SDK or on OPC PLC, so only the queue size shows here.
        await using var client = await rig.ConnectTestClientAsync();
        var tags = new[] { Tag(client, "Scalar.Int32", 100), Tag(client, "Scalar.Double", 100) };
        await using var connection = await ConnectAsync(new OpcUaSettings { PublishingInterval = 100, QueueSize = 10, DiscardOldest = false }, tags);

        var subscription = await CreatedSubscriptionAsync(connection, tags.Length);

        Assert.All(tags, tag => Assert.Equal(10u, Item(subscription, tag).CurrentQueueSize));
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-33")]
    [Trait("Requirement", "FDS-OPC-10.10")]
    [Trait("Requirement", "SDS-OPC-258")]
    public async Task Without_a_configured_queue_size_the_server_default_applies()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = new[] { Tag(client, "Scalar.Int32", 100) };
        await using var connection = await ConnectAsync(new OpcUaSettings { PublishingInterval = 100 }, tags);

        var subscription = await CreatedSubscriptionAsync(connection, tags.Length);

        // A request without a queue size gets the server's default queue size of 1 for a data item.
        Assert.Equal(1u, Item(subscription, tags[0]).CurrentQueueSize);
    }

    [Theory]
    [InlineData(100, 1000)]
    [InlineData(2000, 2000)]
    [Trait("TestCase", "IT-OPC-35")]
    [Trait("Requirement", "FDS-OPC-23.9")]
    [Trait("Requirement", "SDS-OPC-165")]
    public async Task Keep_alive_interval_is_at_most_1000_ms_or_one_publishing_interval_above_that(int publishingInterval, int keepAliveLimit)
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = new[] { Tag(client, "Scalar.Int32", 100) };
        await using var connection = await ConnectAsync(new OpcUaSettings { PublishingInterval = publishingInterval }, tags);

        var subscription = await CreatedSubscriptionAsync(connection, tags.Length);

        // OPC PLC accepts the requested counts, so the revised keep-alive interval equals the requested one.
        var keepAlive = subscription.CurrentPublishingInterval * subscription.CurrentKeepAliveCount;
        if (publishingInterval > 1000)
        {
            Assert.Equal(TimeSpan.FromMilliseconds(keepAliveLimit), keepAlive);
        }
        else
        {
            Assert.InRange(keepAlive, TimeSpan.Zero, TimeSpan.FromMilliseconds(keepAliveLimit));
        }
    }

    [Theory]
    [InlineData(InterfaceProfile.None, false)]
    [InlineData(InterfaceProfile.Euromap77, true)]
    [Trait("Requirement", "FDS-EMAP-11.3")]
    [Trait("Requirement", "FDS-CMP-11.4")]
    [Trait("Requirement", "FDS-CMP-11.5")]
    [Trait("Requirement", "SDS-CMP-05")]
    [Trait("Requirement", "SDS-CMP-06")]
    public async Task Connected_session_has_a_euromap_part_only_for_the_euromap77_profile(InterfaceProfile profile, bool expected)
    {
        await using var client = await rig.ConnectTestClientAsync();
        await using var connection = await ConnectAsync(new OpcUaSettings { PublishingInterval = 100, InterfaceProfile = profile },
            [Tag(client, "Scalar.Int32", 100)]);

        Assert.Equal(expected, connection.Connection.CompanionSession is not null);
    }

    [Fact]
    [Trait("Requirement", "FDS-CMP-01.1")]
    [Trait("Requirement", "FDS-CMP-01.2")]
    [Trait("Requirement", "SDS-CMP-13")]
    [Trait("Requirement", "SDS-CMP-14")]
    public async Task Namespace_uri_address_is_monitored_at_the_namespace_index_of_the_session()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tag = Tag(client, "Scalar.Int32", 100);
        tag.Address = $"nsu={OpcUaTestClient.TestNamespaceUri};s=Scalar.Int32";
        await using var connection = await ConnectAsync(new OpcUaSettings { PublishingInterval = 100 }, [tag]);

        var subscription = await CreatedSubscriptionAsync(connection, 1);

        // OPC PLC creates the item only for a node it has, so the URI resolved to the index of its test namespace.
        Assert.True(Item(subscription, tag).Created);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "FDS-CMP-01.1")]
    [Trait("Requirement", "FDS-CMP-01.2")]
    [Trait("Requirement", "SDS-OPC-352")]
    [Trait("Requirement", "SDS-OPC-358")]
    [Trait("Requirement", "SDS-CMP-15")]
    public async Task Write_to_a_namespace_uri_output_tag_reaches_the_node_at_the_namespace_index_of_the_session()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tag = Tag(client, "Scalar.Int32", 100);
        tag.TagType = TagType.Output;
        tag.Address = $"nsu={OpcUaTestClient.TestNamespaceUri};s=Scalar.Int32";
        await using var connection = await ConnectAsync(new OpcUaSettings { PublishingInterval = 100 }, [tag]);
        IOpcUaTagWriter writer = connection.Connection;

        var status = await writer.WriteAsync(tag, new Opc.Ua.Variant(-1234567), CancellationToken.None);

        Assert.True(Opc.Ua.StatusCode.IsGood(status), $"write status {status}");
        var read = await client.ReadAsync(client.TestNode("Scalar.Int32"));
        Assert.Equal(-1234567, read.WrappedValue.AsBoxedObject());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "SDS-OPC-353")]
    public async Task Write_to_an_address_that_does_not_resolve_in_the_session_throws_InvalidOperationException()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tag = Tag(client, "Scalar.Int32", 100);
        tag.TagType = TagType.Output;
        await using var connection = await ConnectAsync(new OpcUaSettings { PublishingInterval = 100 }, [tag]);
        tag.Address = "nsu=urn:scada-test:not-on-server;s=Scalar.Int32";

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            connection.Connection.WriteAsync(tag, new Opc.Ua.Variant(1), CancellationToken.None));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "FDS-CMP-02.1")]
    [Trait("Requirement", "SDS-CMP-16")]
    [Trait("Requirement", "SDS-CMP-20")]
    public async Task Write_to_a_browse_path_output_tag_reaches_the_translated_node()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tag = Tag(client, "Scalar.Int32", 100);
        tag.TagType = TagType.Output;
        await using var connection = await ConnectAsync(new OpcUaSettings { PublishingInterval = 100 }, [tag]);
        // OPC PLC has no IMM interface, so the view services stand in for the DeviceSet and translate to the OPC PLC node.
        var views = BrowsePathViews(connection.Connection, client.TestNode("Scalar.Int32"));
        tag.Address = "imm=IMM_1/Status/State";

        var status = await connection.Connection.WriteAsync(tag, new Opc.Ua.Variant(-7654321), CancellationToken.None);

        Assert.True(Opc.Ua.StatusCode.IsGood(status), $"write status {status}");
        Assert.Single(views.Translated);
        var read = await client.ReadAsync(client.TestNode("Scalar.Int32"));
        Assert.Equal(-7654321, read.WrappedValue.AsBoxedObject());
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-16.1")]
    [Trait("Requirement", "FDS-CMP-02.3")]
    [Trait("Requirement", "SDS-CMP-16")]
    [Trait("Requirement", "SDS-OPC-353")]
    public async Task Write_to_a_browse_path_that_does_not_resolve_throws_InvalidOperationException()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tag = Tag(client, "Scalar.Int32", 100);
        tag.TagType = TagType.Output;
        await using var connection = await ConnectAsync(new OpcUaSettings { PublishingInterval = 100 }, [tag]);
        var views = BrowsePathViews(connection.Connection, null);
        tag.Address = "imm=IMM_1/Status/State";

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            connection.Connection.WriteAsync(tag, new Opc.Ua.Variant(1), CancellationToken.None));
        Assert.Single(views.Translated);
    }

    /// <summary>Gives the connection a DeviceSet with the IMM interface IMM_1 whose browse paths lead to <paramref name="target"/>.</summary>
    private static DeviceSetViews BrowsePathViews(OpcUaConnection connection, Opc.Ua.NodeId? target)
    {
        var namespaces = new Opc.Ua.NamespaceTable(connection.NamespaceUris!.ToArray());
        var diIndex = (ushort)namespaces.GetIndexOrAppend(EuromapIds.DiNamespace);
        var views = new DeviceSetViews(new Opc.Ua.NodeId(5001u, diIndex), target);
        connection.NamespaceUris = namespaces;
        connection.ViewServices = views;
        return views;
    }

    /// <summary>View services with one IMM interface IMM_1 under the DeviceSet, translating every path to one target, or to none.</summary>
    private sealed class DeviceSetViews(Opc.Ua.NodeId deviceSet, Opc.Ua.NodeId? target) : Opc.Ua.IViewServiceSetClientMethods
    {
        public List<Opc.Ua.BrowsePath> Translated { get; } = [];

        public ValueTask<Opc.Ua.BrowseResponse> BrowseAsync(Opc.Ua.RequestHeader? requestHeader, Opc.Ua.ViewDescription? view,
            uint requestedMaxReferencesPerNode, Opc.Ua.ArrayOf<Opc.Ua.BrowseDescription> nodesToBrowse, CancellationToken ct)
        {
            var imm = new Opc.Ua.ReferenceDescription { NodeId = new Opc.Ua.NodeId("IMM_1", 1), BrowseName = new Opc.Ua.QualifiedName("IMM_1", 1) };
            var results = nodesToBrowse.Span.ToArray().Select(d => new Opc.Ua.BrowseResult
            {
                StatusCode = Opc.Ua.StatusCodes.Good,
                References = d.NodeId == deviceSet ? new[] { imm } : Array.Empty<Opc.Ua.ReferenceDescription>()
            });
            return ValueTask.FromResult(new Opc.Ua.BrowseResponse { Results = results.ToArray() });
        }

        public ValueTask<Opc.Ua.TranslateBrowsePathsToNodeIdsResponse> TranslateBrowsePathsToNodeIdsAsync(Opc.Ua.RequestHeader? requestHeader,
            Opc.Ua.ArrayOf<Opc.Ua.BrowsePath> browsePaths, CancellationToken ct)
        {
            Translated.AddRange(browsePaths.Span);
            var result = target is { } node
                ? new Opc.Ua.BrowsePathResult
                {
                    StatusCode = Opc.Ua.StatusCodes.Good,
                    Targets = new[] { new Opc.Ua.BrowsePathTarget { TargetId = node, RemainingPathIndex = uint.MaxValue } }
                }
                : new Opc.Ua.BrowsePathResult { StatusCode = Opc.Ua.StatusCodes.BadNoMatch };
            return ValueTask.FromResult(new Opc.Ua.TranslateBrowsePathsToNodeIdsResponse { Results = new[] { result } });
        }

        public ValueTask<Opc.Ua.BrowseNextResponse> BrowseNextAsync(Opc.Ua.RequestHeader? requestHeader, bool releaseContinuationPoints,
            Opc.Ua.ArrayOf<Opc.Ua.ByteString> continuationPoints, CancellationToken ct) => throw new NotSupportedException();

        public ValueTask<Opc.Ua.RegisterNodesResponse> RegisterNodesAsync(Opc.Ua.RequestHeader? requestHeader,
            Opc.Ua.ArrayOf<Opc.Ua.NodeId> nodesToRegister, CancellationToken ct) => throw new NotSupportedException();

        public ValueTask<Opc.Ua.UnregisterNodesResponse> UnregisterNodesAsync(Opc.Ua.RequestHeader? requestHeader,
            Opc.Ua.ArrayOf<Opc.Ua.NodeId> nodesToUnregister, CancellationToken ct) => throw new NotSupportedException();
    }

    private static Tag Tag(OpcUaTestClient client, string node, int scanRate) => new()
    {
        Name = node,
        Address = client.TestAddress(node),
        DataType = DataType.Double,
        TagType = TagType.Input,
        ScanRate = scanRate
    };

    private static Opc.Ua.Client.Subscriptions.MonitoredItems.IMonitoredItem Item(ISubscription subscription, Tag tag)
    {
        Assert.True(subscription.MonitoredItems.TryGetMonitoredItemByName(tag.Id.ToString(), out var item), $"{tag.Name} is monitored");
        return item!;
    }

    private static async Task<ISubscription> CreatedSubscriptionAsync(TestConnection connection, int items)
    {
        ISubscription? subscription = null;
        await Eventually.HoldsAsync(() => (subscription = connection.Connection.Subscription) is { Created: true }
                && subscription.MonitoredItems.Items.Count(i => i.Created) == items,
            Eventually.DefaultDeadline, $"the subscription and its {items} monitored items are created");
        return subscription!;
    }

    /// <summary>Creates an <see cref="OpcUaConnection"/> from the service's own registrations, and connects it to the shared OPC PLC.</summary>
    private async Task<TestConnection> ConnectAsync(OpcUaSettings settings, IReadOnlyList<Tag> tags)
    {
        var root = new TempDirectory();
        var pkiRoot = Path.Combine(root.Path, "pki");
        var trusted = Directory.CreateDirectory(Path.Combine(pkiRoot, "trusted", "certs"));
        await File.WriteAllBytesAsync(Path.Combine(trusted.FullName, "opcplc.der"), rig.OpcPlc.Certificate);
        var builder = OpcUaDeviceServiceHost.CreateBuilder(["--environment=Development", $"--contentRoot={root.Path}"]);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["OpcUa:PkiRoot"] = pkiRoot });
        // Built, never started: only the registrations are used, so no worker runs.
        var app = OpcUaDeviceServiceHost.Build(builder);
        var connection = ActivatorUtilities.CreateInstance<OpcUaConnection>(app.Services);
        settings.EndpointUrl = rig.ServiceEndpointUrl;
        settings.SessionTimeout = 10000;
        settings.SilenceLimit = 10000;
        var device = new Device { Name = "ItT1", DeviceType = DeviceType.OpcUa, ReconnectPeriod = 500 };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var result = new TestConnection(connection, app, root);
        try
        {
            await connection.ConnectAsync(device, settings, tags, deadline.Token);
        }
        catch
        {
            await result.DisposeAsync();
            throw;
        }

        return result;
    }

    /// <summary>A connected <see cref="OpcUaConnection"/> with the host it was made from.</summary>
    private sealed class TestConnection(OpcUaConnection connection, WebApplication app, TempDirectory root) : IAsyncDisposable
    {
        public OpcUaConnection Connection => connection;

        public async ValueTask DisposeAsync()
        {
            await connection.CloseAsync(CancellationToken.None);
            await connection.DisposeAsync();
            await app.DisposeAsync();
            root.Dispose();
        }
    }
}
