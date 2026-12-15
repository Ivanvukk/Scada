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
        => HoldsAsync(() => Task.FromResult(condition()), deadline, () => because);

    /// <summary>Waits until <paramref name="condition"/> is true. <paramref name="because"/> is built only on failure, so it can show the last state.</summary>
    /// <param name="condition">Condition to poll.</param>
    /// <param name="deadline">Time allowed, the FDS limit where one exists.</param>
    /// <param name="because">Builds the failure message.</param>
    /// <returns>The time it took until the condition held.</returns>
    public static Task<TimeSpan> HoldsAsync(Func<bool> condition, TimeSpan deadline, Func<string> because)
        => HoldsAsync(() => Task.FromResult(condition()), deadline, because);

    /// <summary>Waits until the asynchronous <paramref name="condition"/> is true, and fails the test when <paramref name="deadline"/> passes first.</summary>
    /// <param name="condition">Condition to poll.</param>
    /// <param name="deadline">Time allowed, the FDS limit where one exists.</param>
    /// <param name="because">Text of the failure message.</param>
    /// <returns>The time it took until the condition held.</returns>
    public static Task<TimeSpan> HoldsAsync(Func<Task<bool>> condition, TimeSpan deadline, string because)
        => HoldsAsync(condition, deadline, () => because);

    /// <summary>Waits until the asynchronous <paramref name="condition"/> is true. <paramref name="because"/> is built only on failure.</summary>
    /// <param name="condition">Condition to poll.</param>
    /// <param name="deadline">Time allowed, the FDS limit where one exists.</param>
    /// <param name="because">Builds the failure message.</param>
    /// <returns>The time it took until the condition held.</returns>
    public static async Task<TimeSpan> HoldsAsync(Func<Task<bool>> condition, TimeSpan deadline, Func<string> because)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            if (await condition())
            {
                return watch.Elapsed;
            }

            if (watch.Elapsed >= deadline)
            {
                Assert.Fail($"Not true within {deadline.TotalMilliseconds} ms: {because()}");
            }

            await Task.Delay(PollInterval);
        }
    }
}
