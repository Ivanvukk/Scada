using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Opc.Ua;
using Scada.Domain.Devices;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.IntegrationTests.Rig;
using Scada.OpcUaDeviceService.OpcUa.Security;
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
    /// <summary>A retry may start this much before one reconnect period after the failure: timers do not fire early.</summary>
    /// <remarks>Still rules out an immediate retry and a period measured from the attempt start.</remarks>
    private static readonly TimeSpan RetryEarlyAllowance = TimeSpan.FromMilliseconds(250);

    /// <summary>A retry may start this much after one reconnect period after the failure: scheduling and logging delay.</summary>
    /// <remarks>Still rules out the default reconnect period of 5000 ms.</remarks>
    private static readonly TimeSpan RetryLateAllowance = TimeSpan.FromMilliseconds(625);

    /// <summary>Time after one reconnect period for the attempt against the enabled proxy to connect.</summary>
    /// <remarks>Still rules out a service that stops retrying or waits the default reconnect period of 5000 ms.</remarks>
    private static readonly TimeSpan ReconnectAllowance = TimeSpan.FromMilliseconds(2500);

    /// <summary>The last server contact may lie up to 1 keep-alive interval (1000 ms, FDS-OPC-23.9) and this jitter before the loss.</summary>
    private static readonly TimeSpan LastContactWindow = TimeSpan.FromMilliseconds(1000) + TimeSpan.FromMilliseconds(500);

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
        await using var consumer = await BrokerConsumer.StartAsync(rig.DirectBrokerUri, device.DeviceId, [tag.Id]);

        await using var service = await ServiceUnderTest.StartAsync(rig, device, output);

        await WaitForStateAsync(consumer, DeviceState.Connected);
        // At Connected, the subscription and its monitored item exist on the server.
        var session = await client.SessionNamedAsync($"Scada.{device.DeviceName}");
        Assert.NotNull(session);
        var subscription = Assert.Single(await client.SubscriptionsOfAsync(session.SessionId));
        Assert.Equal(1u, subscription.MonitoredItemCount);
        // Other tests' sessions may still be open on the shared OPC PLC, so only the sessions named after this device are counted.
        await Eventually.HoldsAsync(async ct => await client.CountSessionsNamedAsync($"Scada.{device.DeviceName}", ct) == 1, Eventually.DefaultDeadline,
            $"exactly one session named Scada.{device.DeviceName} is open");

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

    [Fact]
    [Trait("TestCase", "IT-OPC-03")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-06.5")]
    [Trait("Requirement", "FDS-OPC-17.25")]
    [Trait("Requirement", "FDS-OPC-20.1")]
    [Trait("Requirement", "FDS-OPC-20.9")]
    [Trait("Requirement", "FDS-OPC-20.10")]
    public async Task Failed_initial_connection_stays_Connecting_and_is_retried_every_reconnect_period_until_it_succeeds()
    {
        var device = new TestDeviceConfiguration { EndpointUrl = rig.ServiceEndpointUrl, DeviceName = "It03" };
        await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, false);
        try
        {
            await using var service = await ServiceUnderTest.StartAsync(rig, device, output);
            await Eventually.HoldsAsync(() => service.ConnectionEvents().Any(e => e.Outcome.StartsWith("Failed", StringComparison.Ordinal)),
                Eventually.DefaultDeadline, "the first connection attempt fails");
            // FDS-OPC-20.9, 20.10: the failed attempt is logged with the device, the status code, and the network error message.
            var failure = service.Logs.Entries.First(e => e.Level == LogLevel.Error && e.Properties.ContainsKey("ErrorMessage"));
            output.WriteLine($"Failed attempt entry: {failure.Message}");
            Assert.Equal("It03", failure.Properties["DeviceName"]);
            Assert.False(string.IsNullOrWhiteSpace(failure.Properties["StatusCode"]?.ToString()), "the entry carries the status code");
            Assert.False(string.IsNullOrWhiteSpace(failure.Properties["ErrorMessage"]?.ToString()), "the entry carries the network error message");
            // Step 2 of the case: the proxy stays down for 2 s.
            await Task.Delay(TimeSpan.FromSeconds(2));

            var enabledAt = DateTimeOffset.UtcNow;
            await rig.Proxies.SetEnabledAsync(rig.OpcPlc.ProxyName, true);
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.New == DeviceState.Connected), ReconnectPeriod + ReconnectAllowance,
                "Connected within 1 reconnect period + allowance after the proxy is enabled");

            // FDS-OPC-17.25: failed attempts keep the device Connecting until it connects.
            var states = service.StateChanges();
            Assert.Equal(DeviceState.Connected, states.SkipWhile(c => c.New != DeviceState.Connecting).Skip(1).First().New);
            var connected = states.First(c => c.New == DeviceState.Connected);
            Assert.InRange(connected.At - enabledAt, TimeSpan.MinValue, ReconnectPeriod + ReconnectAllowance);

            var events = service.ConnectionEvents();
            var attempts = events.Where(e => e.Outcome == "AttemptStarted").Select(e => e.At).ToList();
            Assert.True(attempts.Count >= 3, $"Several attempts while the proxy is down; got {attempts.Count}");
            // FDS-OPC-06.5: the next attempt starts one reconnect period after the failure (- 250 ms, + 625 ms). An attempt against a
            // closed proxy can itself take up to about 1 s, so the period is measured from the failure, not from the attempt start.
            for (var i = 1; i < attempts.Count; i++)
            {
                var failedAt = events.Last(e => e.At <= attempts[i] && e.Outcome.StartsWith("Failed", StringComparison.Ordinal)).At;
                Assert.True(failedAt >= attempts[i - 1], $"Attempt {i} failed before attempt {i + 1} started");
                Assert.InRange(attempts[i] - failedAt, ReconnectPeriod - RetryEarlyAllowance, ReconnectPeriod + RetryLateAllowance);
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
    [Trait("Requirement", "FDS-OPC-17.24")]
    [Trait("Requirement", "FDS-OPC-12.6")]
    [Trait("Requirement", "FDS-OPC-12.7")]
    [Trait("Requirement", "FDS-OPC-23.11")]
    public async Task Lost_connection_publishes_Bad_with_the_last_contact_time_and_reconnects_every_reconnect_period()
    {
        await using var client = await rig.ConnectTestClientAsync();
        var tags = FastTags(client, 5);
        var device = new TestDeviceConfiguration
        {
            EndpointUrl = rig.ServiceEndpointUrl,
            DeviceName = "It04",
            Tags = tags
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
            await Eventually.HoldsAsync(() => service.StateChanges().Any(c => c.At >= lostFrom && c.New == DeviceState.Connecting),
                TimeSpan.FromSeconds(3), "Connecting within 3 s after the loss");
            await Eventually.HoldsAsync(() => tags.All(t => consumer.Values.Skip(skip).Any(v => v.TagId == t.Id && v.Quality == Quality.Bad)),
                TimeSpan.FromSeconds(3) - (DateTimeOffset.UtcNow - lostFrom), "every tag is published Bad within 3 s after the loss");

            foreach (var tag in tags)
            {
                var bad = consumer.Values.Skip(skip).First(v => v.TagId == tag.Id && v.Quality == Quality.Bad);
                Assert.InRange(bad.ReceivedAt, lostFrom, lostFrom.AddSeconds(3));
                var timestamp = DateTimeOffset.Parse(bad.Timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                // The last server contact: at or before the loss. Still rules out the detection time and a stale contact.
                Assert.InRange(timestamp, lostFrom - LastContactWindow, lostAt);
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

        // FDS-OPC-06.4: after each failed attempt, the next one starts one reconnect period later (- 250 ms, + 625 ms).
        var events = service.ConnectionEvents().Where(e => e.At >= lostFrom).ToList();
        var attempts = events.Where(e => e.Outcome == "AttemptStarted").Select(e => e.At).ToList();
        Assert.True(attempts.Count >= 2, $"Several reconnect attempts while the proxy is down; got {attempts.Count}");
        for (var i = 1; i < attempts.Count; i++)
        {
            var failedAt = events.Last(e => e.At <= attempts[i] && e.Outcome.StartsWith("Failed", StringComparison.Ordinal)).At;
            Assert.True(failedAt >= attempts[i - 1], $"Attempt {i} failed before attempt {i + 1} started");
            Assert.InRange(attempts[i] - failedAt, ReconnectPeriod - RetryEarlyAllowance, ReconnectPeriod + RetryLateAllowance);
        }
    }

    [Fact]
    [Trait("TestCase", "IT-OPC-05")]
    [Trait("Requirement", "FDS-OPC-01.1")]
    [Trait("Requirement", "FDS-OPC-01.7")]
    [Trait("Requirement", "FDS-OPC-06.4")]
    [Trait("Requirement", "FDS-OPC-17.24")]
    public async Task Server_down_longer_than_the_session_timeout_stays_Connecting_and_reconnects_with_one_session()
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
        var connected = service.StateChanges().First(c => c.At >= stoppedAt && c.New == DeviceState.Connected);
        output.WriteLine($"Connected {(connected.At - readyAt).TotalMilliseconds:F0} ms after OPC PLC logged its start.");

        // FDS-OPC-17.24 and 06.4: the loss enters Connecting, the service never stops retrying, so no Faulted.
        var afterStop = service.StateChanges().Where(c => c.At >= stoppedAt).ToList();
        Assert.Equal(DeviceState.Connecting, afterStop[0].New);
        Assert.DoesNotContain(afterStop, c => c.New == DeviceState.Faulted);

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

    [Fact]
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
