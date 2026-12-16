using System.Diagnostics;

namespace Scada.OpcUaDeviceService.IntegrationTests.Rig;

/// <summary>
/// Polls a condition until it holds or a deadline passes. Tests wait with this helper, never with a bare delay.
/// </summary>
internal static class Eventually
{
    /// <summary>Default deadline where the FDS states no limit.</summary>
    public static readonly TimeSpan DefaultDeadline = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>Waits until <paramref name="condition"/> is true, and fails the test when <paramref name="deadline"/> passes first.</summary>
    /// <param name="condition">Condition to poll.</param>
    /// <param name="deadline">Time allowed, the FDS limit where one exists.</param>
    /// <param name="because">Text of the failure message.</param>
    /// <returns>The time it took until the condition held.</returns>
    public static Task<TimeSpan> HoldsAsync(Func<bool> condition, TimeSpan deadline, string because)
        => HoldsAsync(_ => Task.FromResult(condition()), deadline, () => because);

    /// <summary>Waits until <paramref name="condition"/> is true. <paramref name="because"/> is built only on failure, so it can show the last state.</summary>
    /// <param name="condition">Condition to poll.</param>
    /// <param name="deadline">Time allowed, the FDS limit where one exists.</param>
    /// <param name="because">Builds the failure message.</param>
    /// <returns>The time it took until the condition held.</returns>
    public static Task<TimeSpan> HoldsAsync(Func<bool> condition, TimeSpan deadline, Func<string> because)
        => HoldsAsync(_ => Task.FromResult(condition()), deadline, because);

    /// <summary>Waits until the asynchronous <paramref name="condition"/> is true, and fails the test when <paramref name="deadline"/> passes first.</summary>
    /// <param name="condition">Condition to poll. Its token is cancelled when the deadline passes.</param>
    /// <param name="deadline">Time allowed, the FDS limit where one exists.</param>
    /// <param name="because">Text of the failure message.</param>
    /// <returns>The time it took until the condition held.</returns>
    public static Task<TimeSpan> HoldsAsync(Func<CancellationToken, Task<bool>> condition, TimeSpan deadline, string because)
        => HoldsAsync(condition, deadline, () => because);

    /// <summary>Waits until the asynchronous <paramref name="condition"/> is true. <paramref name="because"/> is built only on failure.</summary>
    /// <param name="condition">Condition to poll. Its token is cancelled when the deadline passes.</param>
    /// <param name="deadline">Time allowed, the FDS limit where one exists.</param>
    /// <param name="because">Builds the failure message.</param>
    /// <returns>The time it took until the condition held.</returns>
    public static async Task<TimeSpan> HoldsAsync(Func<CancellationToken, Task<bool>> condition, TimeSpan deadline, Func<string> because)
    {
        var watch = Stopwatch.StartNew();
        using var remaining = new CancellationTokenSource(deadline);
        while (true)
        {
            try
            {
                if (await condition(remaining.Token))
                {
                    return watch.Elapsed;
                }
            }
            catch (OperationCanceledException) when (remaining.IsCancellationRequested)
            {
                // The condition ran into the deadline: fall through to the failure below.
            }

            if (watch.Elapsed >= deadline)
            {
                Assert.Fail($"Not true within {deadline.TotalMilliseconds} ms: {because()}");
            }

            try
            {
                await Task.Delay(PollInterval, remaining.Token);
            }
            catch (OperationCanceledException)
            {
                // Deadline reached while waiting: the next round checks once more, then fails.
            }
        }
    }

    /// <summary>
    /// Checks that <paramref name="condition"/> stays false for the whole of <paramref name="period"/>, and fails the test as soon as it holds.
    /// </summary>
    /// <param name="condition">Condition that must not hold.</param>
    /// <param name="period">Time to watch, for example 3 reconnect periods.</param>
    /// <param name="because">Builds the failure message.</param>
    public static async Task NeverAsync(Func<CancellationToken, Task<bool>> condition, TimeSpan period, Func<string> because)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < period)
        {
            if (await condition(CancellationToken.None))
            {
                Assert.Fail($"Held after {watch.Elapsed.TotalMilliseconds:F0} ms of {period.TotalMilliseconds} ms: {because()}");
            }

            await Task.Delay(PollInterval);
        }
    }

    /// <summary>Checks that <paramref name="condition"/> stays false for the whole of <paramref name="period"/>.</summary>
    public static Task NeverAsync(Func<bool> condition, TimeSpan period, Func<string> because)
        => NeverAsync(_ => Task.FromResult(condition()), period, because);
}
