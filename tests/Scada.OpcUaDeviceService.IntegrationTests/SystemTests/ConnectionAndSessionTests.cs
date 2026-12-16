using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Scada.OpcUaDeviceService.OpcUa;
using Xunit.Abstractions;
using static Scada.OpcUaDeviceService.IntegrationTests.SystemTests.SystemTestKit;

namespace Scada.OpcUaDeviceService.IntegrationTests.SystemTests;

/// <summary>
/// Section A of the OPC UA integration test plan: connection and session, observed on OPC PLC and the broker.
/// </summary>
[Collection(RigCollection.Name)]
[Trait("Category", "System")]
public sealed class ConnectionAndSessionTests(RigFixture rig, ITestOutputHelper output)
{
    [Theory]
    [InlineData(OpcUaSecurityMode.None)]
    [InlineData(OpcUaSecurityMode.Sign)]
    [InlineData(OpcUaSecurityMode.SignAndEncrypt)]
    [Trait("TestCase", "IT-OPC-01")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-06.1")]
    [Trait("Requirement", "FDS-OPC-17.2")]
    [Trait("Requirement", "FDS-OPC-17.3")]
    public async Task Service_connects_with_the_configured_security_mode_and_reports_Connecting_then_Connected(OpcUaSecurityMode securityMode)
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tag = new TestTag("Int32", client.TestAddress("Scalar.Int32"), DataType.Int32);
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = $"It01{securityMode}",
            SecurityMode = securityMode,
            Tags = [tag]
        };
        var sessionsBefore = await client.CurrentSessionCountAsync();
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [tag.Id]);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await WaitForStateAsync(consumer, DeviceState.Connected);
        // At Connected, the subscription and its monitored item exist on the server.
        var session = await client.SessionNamedAsync($"Scada.{device.DeviceName}");
        Assert.NotNull(session);
        var subscription = Assert.Single(await client.SubscriptionsOfAsync(session.SessionId));
        Assert.Equal(1u, subscription.MonitoredItemCount);
        // Other tests' sessions may still be open on the shared OPC PLC, so the count is a lower bound, and the session is looked up by name.
        await Eventually.HoldsAsync(async ct => await client.CurrentSessionCountAsync(ct) >= sessionsBefore + 1, Eventually.DefaultDeadline,
            $"CurrentSessionCount rises from {sessionsBefore} by at least 1");

        // The broker shows Connected (a change made before the service's broker connection is open is not published, by design;
        // the heartbeat carries the current state). The Connecting-then-Connected order is read from the state-change log.
        Assert.Equal([DeviceState.Connecting, DeviceState.Connected],
            service.StateChanges().Select(c => c.New).SkipWhile(state => state != DeviceState.Connecting).Take(2));

        var security = Assert.Single(await client.SessionSecurityDiagnosticsAsync(), s => s.SessionId == session.SessionId);
        Assert.Equal(Enum.Parse<MessageSecurityMode>(securityMode.ToString()), security.SecurityMode);
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-02")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-06.2")]
    [Trait("Requirement", "FDS-OPC-06.3")]
    public async Task Session_is_named_after_the_device_and_has_the_configured_session_timeout()
    {
        await using var client = await rig.ConnectTestClientAsync();
        // A timeout used nowhere else, so a match cannot come from a default.
        const int sessionTimeout = 12345;
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "Line1", SessionTimeout = sessionTimeout };

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        var session = await WaitForSessionAsync(client, device);
        // OPC PLC shows the revised timeout; it accepts the requested one because its maximum is 3600000 ms.
        Assert.Equal(sessionTimeout, session.ActualSessionTimeout);
    }

    [Fact(Skip = "Product defect, raised to SDS (SDS-OPC-37, 40): ManagedSessionBuilder.ConnectAsync retries the initial connect under the reconnect policy and never fails, so the device stays Connecting, never Faulted, and logs no per-attempt entry.")]
    [Trait("TestCase", "IT-OPC-03")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-06.5")]
    [Trait("Requirement", "FDS-OPC-17.5")]
    [Trait("Requirement", "FDS-OPC-20.1")]
    public async Task Failed_initial_connection_is_Faulted_and_retried_every_reconnect_period_until_it_succeeds()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It03" };
        await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, false);
        try
        {
            await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.New == DeviceState.Faulted), Eventually.DefaultDeadline,
                "the first connection attempt fails with Faulted");
            // Step 2 of the case: the proxy stays down for 2 s.
            await Task.Delay(TimeSpan.FromSeconds(2));

            var enabledAt = DateTimeOffset.UtcNow;
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.New == DeviceState.Connected), TimeSpan.FromMilliseconds(1500),
                "Connected within 1500 ms after the proxy is enabled");

            var states = service.StateChanges();
            Assert.Equal(DeviceState.Faulted, states.SkipWhile(c => c.New != DeviceState.Connecting).Skip(1).First().New);
            var connected = states.First(c => c.New == DeviceState.Connected);
            Assert.InRange((connected.At - enabledAt).TotalMilliseconds, double.MinValue, 1500);

            var events = service.ConnectionEvents();
            var attempts = events.Where(e => e.Outcome == "AttemptStarted").Select(e => e.At).ToList();
            Assert.True(attempts.Count >= 3, $"Several attempts while the proxy is down; got {attempts.Count}");
            for (var i = 1; i < attempts.Count; i++)
            {
                Assert.InRange((attempts[i] - attempts[i - 1]).TotalMilliseconds, 400, 1000);
            }

            // One outcome entry per attempt: each attempt start is followed by exactly one Failed or Connected outcome.
            for (var i = 0; i < attempts.Count; i++)
            {
                var end = i + 1 < attempts.Count ? attempts[i + 1] : DateTimeOffset.MaxValue;
                var outcomes = events.Count(e => e.At >= attempts[i] && e.At < end
                    && (e.Outcome.StartsWith("Failed", StringComparison.Ordinal) || e.Outcome == "Connected"));
                Assert.True(outcomes >= 1, $"Attempt {i + 1} has an outcome entry");
                Assert.True(i + 1 == attempts.Count || outcomes == 1, $"Failed attempt {i + 1} has exactly one outcome entry, got {outcomes}");
            }
        }
        finally
        {
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
        }
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-04")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-06.4")]
    [Trait("Requirement", "FDS-OPC-17.4")]
    [Trait("Requirement", "FDS-OPC-12.6")]
    [Trait("Requirement", "FDS-OPC-12.7")]
    [Trait("Requirement", "FDS-OPC-23.6")]
    public async Task Lost_connection_publishes_Bad_with_the_last_contact_time_and_reconnects_every_reconnect_period()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 5);
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = "It04",
            Tags = tags,
            // The SDK logs each reconnect attempt at Information; the service has no hook of its own for them.
            OpcUaLogLevel = "Information"
        };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);
        await WaitForValuesAsync(consumer, tags);

        var skip = consumer.Values.Count;
        var lostFrom = DateTimeOffset.UtcNow;
        await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, false);
        var lostAt = DateTimeOffset.UtcNow;
        try
        {
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostFrom && c.New is DeviceState.Reconnecting or DeviceState.Faulted),
                TimeSpan.FromSeconds(3), "Reconnecting or Faulted within 3 s after the loss");
            await Eventually.HoldsAsync(() => tags.All(t => consumer.Values.Skip(skip).Any(v => v.TagId == t.Id && v.Quality == Quality.Bad)),
                TimeSpan.FromSeconds(3) - (DateTimeOffset.UtcNow - lostFrom), "every tag is published Bad within 3 s after the loss");

            foreach (var tag in tags)
            {
                var bad = consumer.Values.Skip(skip).First(v => v.TagId == tag.Id && v.Quality == Quality.Bad);
                Assert.InRange(bad.ReceivedAt, lostFrom, lostFrom.AddSeconds(3));
                var timestamp = DateTimeOffset.Parse(bad.Timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                // The last server contact: at or before the loss, and at most 1 s before it (keep-alive interval at most 1000 ms).
                Assert.InRange(timestamp, lostFrom.AddSeconds(-1), lostAt);
            }

            // The case keeps the proxy down for 3 s.
            var remaining = TimeSpan.FromSeconds(3) - (DateTimeOffset.UtcNow - lostFrom);
            if (remaining > TimeSpan.Zero)
            {
                await Task.Delay(remaining);
            }
        }
        finally
        {
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
        }

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At > lostAt && c.New == DeviceState.Connected), Eventually.DefaultDeadline,
            "Connected again after the proxy is enabled");

        var reconnects = ReconnectAttempts(service, lostFrom);
        Assert.True(reconnects.Count >= 2, $"Several reconnect attempts while the proxy is down; got {reconnects.Count}");
        for (var i = 1; i < reconnects.Count; i++)
        {
            Assert.InRange((reconnects[i] - reconnects[i - 1]).TotalMilliseconds, 250, 750);
        }
    }

    /// <summary>Times of the SDK's reconnect attempts after <paramref name="from"/>, read from the SDK's own log entries.</summary>
    private static List<DateTimeOffset> ReconnectAttempts(ServiceUnderTest service, DateTimeOffset from)
        => service.Logs.Entries
            .Where(e => e.Timestamp >= from && e.Category.StartsWith("Opc.Ua", StringComparison.Ordinal)
                && e.Message.StartsWith("ManagedSession: Reconnecting", StringComparison.Ordinal))
            .Select(e => e.Timestamp)
            .ToList();

    [Fact(Skip = "Cannot run as written, raised to SDS (SDS-OPC-42): ManagedSession 2.0.3 never stops reconnecting. After 5 s down with session timeout 2000 ms it went Reconnecting, then Connected on its own, so Faulted and the new attempt never happen.")]
    [Trait("TestCase", "IT-OPC-05")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-06.6")]
    [Trait("Requirement", "FDS-OPC-17.6")]
    [Trait("Requirement", "FDS-OPC-17.17")]
    public async Task When_reconnection_stops_the_device_is_Faulted_and_a_new_attempt_follows_within_one_reconnect_period()
    {
        await using var server = await rig.StartOwnOpcPlcAsync();
        var device = new TestDeviceConfiguration { EndpointUrl = server.ServiceEndpointUrl, DeviceName = "It05", SessionTimeout = 2000 };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output, server);
        await WaitForStateAsync(consumer, DeviceState.Connected);

        var stoppedAt = DateTimeOffset.UtcNow;
        await server.Container.StopAsync();
        // Step 2 of the case: OPC PLC stays down for 5 s, longer than the session timeout of 2000 ms.
        await Task.Delay(TimeSpan.FromSeconds(5));

        var restartAt = DateTime.UtcNow;
        await server.Container.StartAsync();
        var readyAt = await WaitUntilOpcPlcStartedAsync(server, restartAt);
        server.RefreshDirectEndpoint();

        await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= stoppedAt && c.New == DeviceState.Connected), TimeSpan.FromSeconds(10),
            "Connected again after OPC PLC is back");
        Assert.Contains(service.StateChanges(), c => c.At >= stoppedAt && c.New == DeviceState.Faulted);
        var connected = service.StateChanges().First(c => c.At >= stoppedAt && c.New == DeviceState.Connected);
        output.WriteLine($"Connected {(connected.At - readyAt).TotalMilliseconds:F0} ms after OPC PLC logged its start.");

        // A new attempt (Connecting) follows Faulted within 1 reconnect period, and Faulted stays until then.
        var afterStop = service.StateChanges().Where(c => c.At >= stoppedAt).ToList();
        var faulted = afterStop.FindIndex(c => c.New == DeviceState.Faulted);
        Assert.Equal(DeviceState.Connecting, afterStop[faulted + 1].New);
        Assert.InRange((afterStop[faulted + 1].At - afterStop[faulted].At).TotalMilliseconds, 0, ReconnectPeriod.TotalMilliseconds);

        await using var client = await server.ConnectTestClientAsync();
        Assert.Equal(1, await client.CountSessionsNamedAsync($"Scada.{device.DeviceName}"));
    }

    /// <summary>Waits until OPC PLC logs its start message after <paramref name="since"/>, and returns that time: OPC PLC is ready again.</summary>
    private static async Task<DateTimeOffset> WaitUntilOpcPlcStartedAsync(OpcPlcServer server, DateTime since)
    {
        var readyAt = DateTimeOffset.MinValue;
        await Eventually.HoldsAsync(async ct =>
        {
            var (stdout, _) = await server.Container.GetLogsAsync(since, default, false, ct);
            if (!stdout.Contains("PLC simulation started", StringComparison.Ordinal))
            {
                return false;
            }

            readyAt = DateTimeOffset.UtcNow;
            return true;
        }, TimeSpan.FromSeconds(30), "OPC PLC starts again");
        return readyAt;
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-06")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-06.7")]
    [Trait("Requirement", "FDS-OPC-23.3")]
    [Trait("Requirement", "FDS-OPC-17.14")]
    public async Task Shutdown_publishes_Bad_for_every_tag_reports_Stopped_and_closes_the_session()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 5);
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It06", Tags = tags };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, tags.Select(t => t.Id));
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);
        await WaitForValuesAsync(consumer, tags);
        await WaitForSessionAsync(client, device);
        var sessionsBefore = await client.CurrentSessionCountAsync();
        var skipValues = consumer.Values.Count;
        var skipStates = consumer.States.Count;

        await service.StopAsync(service.ShutdownTimeout);

        await Eventually.HoldsAsync(() => tags.All(t => consumer.Values.Skip(skipValues).Any(v => v.TagId == t.Id && v.Quality == Quality.Bad)),
            Eventually.DefaultDeadline, "every tag is published Bad at shutdown");
        await WaitForStateAsync(consumer, DeviceState.Stopped, skip: skipStates);
        // A session that is not closed stays until its timeout of 10000 ms, so a session gone within 5 s was closed.
        await Eventually.HoldsAsync(
            async ct => !await HasSessionAsync(client, device, ct) && await client.CurrentSessionCountAsync(ct) <= sessionsBefore - 1,
            Eventually.DefaultDeadline, "the session is closed and CurrentSessionCount drops by at least 1");
    }

    [Fact(Skip = "Product defect, raised to SDS (SDS-OPC-179): at shutdown the worker closes with CloseAsync(CancellationToken.None), unbounded; with a silent server the host runs into its 30 s shutdown timeout and logs no close error.")]
    [Trait("TestCase", "IT-OPC-07")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-19.4")]
    [Trait("Requirement", "FDS-OPC-19.5")]
    public async Task Failed_session_close_at_shutdown_is_logged_and_the_host_still_stops_in_time()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It07" };
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, []);
        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
        await WaitForStateAsync(consumer, DeviceState.Connected);

        await rig.Proxies.AddToxicAsync(rig.OpcPlc.ProxyName, "silence", "timeout", "upstream", new Dictionary<string, int> { ["timeout"] = 0 });
        try
        {
            var watch = Stopwatch.StartNew();
            var stop = await Record.ExceptionAsync(() => service.StopAsync(service.ShutdownTimeout));
            watch.Stop();

            Assert.Null(stop);
            Assert.True(watch.Elapsed < service.ShutdownTimeout, $"The host stopped after {watch.Elapsed}, its shutdown timeout is {service.ShutdownTimeout}");
            Assert.Contains(service.Logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("Closing the session", StringComparison.Ordinal));
        }
        finally
        {
            await rig.Proxies.RemoveToxicAsync(rig.OpcPlc.ProxyName, "silence");
        }
    }
}
