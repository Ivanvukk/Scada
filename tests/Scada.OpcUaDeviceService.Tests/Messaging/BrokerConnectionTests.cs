using Scada.Messaging;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.Messaging;

public sealed class BrokerConnectionTests
{
    [Fact]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "FDS-OPC-16.21")]
    [Trait("Requirement", "SDS-OPC-349")]
    [Trait("Requirement", "SDS-OPC-102")]
    [Trait("Requirement", "SDS-OPC-336")]
    public void Factory_connects_to_the_configured_uri_with_recovery_and_a_10_s_heartbeat()
    {
        var uri = new Uri("amqp://broker.example:5672/");

        var factory = BrokerConnection.CreateFactory(new RabbitMqOptions { Uri = uri });

        Assert.Equal("broker.example", factory.HostName);
        Assert.Equal(5672, factory.Port);
        Assert.True(factory.AutomaticRecoveryEnabled);
        Assert.Equal(TimeSpan.FromSeconds(10), factory.RequestedHeartbeat);
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-15.8")]
    [Trait("Requirement", "SDS-OPC-350")]
    [Trait("Requirement", "SDS-OPC-195")]
    public async Task Failed_attempt_is_logged_and_retried_after_5000_ms()
    {
        var time = new SignalingTimeProvider();
        var attempts = 0;
        var failures = new List<Exception>();

        var run = BrokerConnection.RetryUntilSucceededAsync(
            _ => ++attempts == 1 ? Task.FromException(new InvalidOperationException("unreachable")) : Task.CompletedTask,
            failures.Add,
            time,
            CancellationToken.None);

        Assert.Equal(TimeSpan.FromMilliseconds(5000), await time.NextTimerAsync());
        time.Fake.Advance(TimeSpan.FromMilliseconds(4999));
        Assert.False(run.IsCompleted);
        time.Fake.Advance(TimeSpan.FromMilliseconds(1));

        Assert.True(await run);
        Assert.Equal(2, attempts);
        Assert.IsType<InvalidOperationException>(Assert.Single(failures));
    }

    [Fact]
    [Trait("Requirement", "SDS-OPC-350")]
    public async Task Cancellation_during_the_wait_ends_the_loop_without_success()
    {
        var time = new SignalingTimeProvider();
        using var stopping = new CancellationTokenSource();
        var attempts = 0;

        var run = BrokerConnection.RetryUntilSucceededAsync(
            _ =>
            {
                attempts++;
                return Task.FromException(new InvalidOperationException("unreachable"));
            },
            _ => { },
            time,
            stopping.Token);

        await time.NextTimerAsync();
        await stopping.CancelAsync();

        Assert.False(await run);
        Assert.Equal(1, attempts);
    }

    [Fact]
    [Trait("Requirement", "SDS-OPC-350")]
    public async Task Cancellation_during_the_attempt_ends_the_loop_without_logging()
    {
        using var stopping = new CancellationTokenSource();
        var failures = 0;

        var result = await BrokerConnection.RetryUntilSucceededAsync(
            async ct =>
            {
                await stopping.CancelAsync();
                ct.ThrowIfCancellationRequested();
            },
            _ => failures++,
            new SignalingTimeProvider(),
            stopping.Token);

        Assert.False(result);
        Assert.Equal(0, failures);
    }
}
