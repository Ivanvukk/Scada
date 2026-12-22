using System.Reflection;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scada.ManagementService.Messaging;
using Scada.Messaging;

namespace Scada.ManagementService.Tests.Messaging;

public sealed class DiscoveryResultConsumerTests
{
    [Fact]
    [Trait("Requirement", "FDS-MD-01.6")]
    [Trait("Requirement", "SDS-MD-08")]
    [Trait("Requirement", "SDS-MD-09")]
    public async Task An_unreadable_message_logs_an_Error_with_the_delivery_tag_and_is_rejected_without_a_database()
    {
        var logger = new ListLogger<DiscoveryResultConsumer>();
        // A provider without a database context: an unreadable message must not touch the database.
        await using var services = new ServiceCollection().BuildServiceProvider();
        var consumer = new DiscoveryResultConsumer(
            Options.Create(new RabbitMqOptions()), services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, logger);

        var acknowledge = await consumer.HandleAsync(Encoding.UTF8.GetBytes("{ broken"), 17, CancellationToken.None);

        Assert.False(acknowledge);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("17", entry.Message, StringComparison.Ordinal);
        Assert.NotNull(entry.Exception);
    }

    // Port 1 on the loopback address refuses the connection at once.
    private static readonly Uri UnreachableBroker = new("amqp://127.0.0.1:1/");

    [Fact]
    [Trait("Requirement", "FDS-MD-01.6")]
    [Trait("Requirement", "SDS-MD-09")]
    public async Task The_receive_handler_rejects_an_unreadable_message_without_requeue()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var consumer = new DiscoveryResultConsumer(
            Options.Create(new RabbitMqOptions()), services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System,
            new ListLogger<DiscoveryResultConsumer>());
        var (channel, calls) = RecordingProxy.Create<IChannel>();
        var args = new BasicDeliverEventArgs(
            "consumer", 17, redelivered: false, "exchange", "device.x", new BasicProperties(), Encoding.UTF8.GetBytes("{ broken"));
        // The receive handler is private: call it the way the consumer's ReceivedAsync event does.
        var onReceived = typeof(DiscoveryResultConsumer).GetMethod("OnReceivedAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;

        await (Task)onReceived.Invoke(consumer, [new AsyncEventingBasicConsumer(channel), args])!;

        var reject = Assert.Single(calls.Calls, c => c.Name == nameof(IChannel.BasicRejectAsync));
        Assert.Equal(17UL, reject.Args[0]);
        Assert.Equal(false, reject.Args[1]);
        Assert.DoesNotContain(calls.Calls, c => c.Name is nameof(IChannel.BasicAckAsync) or nameof(IChannel.BasicNackAsync));
    }

    [Fact]
    [Trait("Requirement", "FDS-MD-03.1")]
    [Trait("Requirement", "SDS-MD-34")]
    public async Task Without_a_broker_the_consumer_logs_an_Error_retries_after_5000_ms_and_keeps_running()
    {
        var logger = new ListLogger<DiscoveryResultConsumer>();
        var time = new TimerCountingTimeProvider();
        await using var services = new ServiceCollection().BuildServiceProvider();
        var consumer = new DiscoveryResultConsumer(
            Options.Create(new RabbitMqOptions { Uri = UnreachableBroker }), services.GetRequiredService<IServiceScopeFactory>(), time, logger);

        await consumer.StartAsync(CancellationToken.None);
        try
        {
            // The first attempt fails on a real refused connection, then the retry wait starts.
            await WaitUntilAsync(() => time.TimersCreated == 1);
            var first = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Error, first.Level);
            Assert.NotNull(first.Exception);

            time.Advance(TimeSpan.FromMilliseconds(4999));
            Assert.Single(logger.Entries);

            time.Advance(TimeSpan.FromMilliseconds(1));
            await WaitUntilAsync(() => time.TimersCreated == 2);
            Assert.Equal(2, logger.Entries.Count);
            Assert.All(logger.Entries, e => Assert.Equal(LogLevel.Error, e.Level));
            Assert.False(consumer.ExecuteTask!.IsCompleted);
        }
        finally
        {
            await consumer.StopAsync(CancellationToken.None);
        }
    }

    // Waits on real I/O (a refused TCP connection), so it polls with a wall-clock deadline.
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition not met within 10 s");
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// A fake time provider that counts its timers, so a test knows when the retry wait has started.
    /// </summary>
    private sealed class TimerCountingTimeProvider : FakeTimeProvider
    {
        private int _timersCreated;

        public int TimersCreated => Volatile.Read(ref _timersCreated);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            Interlocked.Increment(ref _timersCreated);
            return timer;
        }
    }
}
