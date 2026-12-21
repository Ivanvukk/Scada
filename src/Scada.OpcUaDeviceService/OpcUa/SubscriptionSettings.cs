using Opc.Ua;
using Opc.Ua.Client;
using Scada.Domain.Devices;
using Scada.OpcUaDeviceService.OpcUa.Security;
using SubscriptionOptions = Opc.Ua.Client.Subscriptions.SubscriptionOptions;

namespace Scada.OpcUaDeviceService.OpcUa;

/// <summary>
/// Calculates the subscription options and session builder arguments from the device settings.
/// </summary>
// SDS-OPC-368 — SubscriptionSettings holds subscription option calculation
internal static class SubscriptionSettings
{
    /// <summary>
    /// Sets the subscription options from the device settings.
    /// </summary>
    /// <param name="options">SDK default subscription options.</param>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <returns>The options for the subscription.</returns>
    // SDS-OPC-67, SDS-OPC-158, SDS-OPC-165, SDS-OPC-307 — Publishing interval, enabled, keep-alive and lifetime counts
    internal static SubscriptionOptions CreateSubscriptionOptions(SubscriptionOptions options, OpcUaSettings settings) => options with
    {
        PublishingInterval = TimeSpan.FromMilliseconds(settings.PublishingInterval),
        PublishingEnabled = true,
        KeepAliveCount = KeepAliveCount(settings.PublishingInterval),
        LifetimeCount = LifetimeCount(settings.PublishingInterval, settings.SessionTimeout)
    };

    /// <summary>
    /// Returns the lifetime count that keeps the subscription alive at least as long as the session.
    /// </summary>
    /// <param name="publishingInterval">Publishing interval in milliseconds, above 0.</param>
    /// <param name="sessionTimeout">Session timeout in milliseconds.</param>
    /// <returns>max(3 × keep-alive count, ceil(sessionTimeout / publishingInterval)).</returns>
    // SDS-OPC-307 — Lifetime count covers the session timeout
    internal static uint LifetimeCount(int publishingInterval, int sessionTimeout)
    {
        var coversSession = (sessionTimeout + (long)publishingInterval - 1) / publishingInterval;
        return (uint)Math.Max(3L * KeepAliveCount(publishingInterval), coversSession);
    }

    /// <summary>
    /// Returns the keep-alive count that requests a keep-alive interval of at most 1000 ms,
    /// or one publishing interval when the publishing interval is above 1000 ms.
    /// </summary>
    /// <param name="publishingInterval">Publishing interval in milliseconds, above 0.</param>
    /// <returns>max(1, 1000 / publishingInterval) in integer division.</returns>
    // SDS-OPC-165 — Keep-alive count max(1, 1000 / PublishingInterval)
    internal static uint KeepAliveCount(int publishingInterval) => (uint)Math.Max(1, 1000 / publishingInterval);

    /// <summary>
    /// Returns the keep-alive interval requested for a publishing interval.
    /// </summary>
    /// <param name="publishingInterval">Publishing interval in milliseconds, above 0.</param>
    /// <returns>The publishing interval times <see cref="KeepAliveCount"/>.</returns>
    // SDS-OPC-286 — Requested keep-alive interval to compare with
    internal static TimeSpan RequestedKeepAliveInterval(int publishingInterval)
        => TimeSpan.FromMilliseconds(publishingInterval) * KeepAliveCount(publishingInterval);

    /// <summary>
    /// Session builder arguments taken from the device and its settings.
    /// </summary>
    /// <param name="EndpointUrl">Endpoint URL of the server.</param>
    /// <param name="SecurityMode">Message security mode of the endpoint.</param>
    /// <param name="SessionName">Name of the session.</param>
    /// <param name="SessionTimeout">Requested session timeout.</param>
    /// <param name="CheckDomain">Whether the endpoint host name is checked against the server certificate.</param>
    /// <param name="SecurityPolicyUri">Security policy URI of the endpoint, or <c>null</c> for any policy.</param>
    internal readonly record struct SessionBuilderArguments(
        string EndpointUrl, MessageSecurityMode SecurityMode, string SessionName, TimeSpan SessionTimeout, bool CheckDomain,
        string? SecurityPolicyUri);

    /// <summary>
    /// Returns the session builder arguments of a device.
    /// </summary>
    /// <param name="device">Device to connect.</param>
    /// <param name="settings">OPC UA settings of the device.</param>
    /// <returns>The arguments for <see cref="ManagedSessionBuilder"/>.</returns>
    internal static SessionBuilderArguments SessionArguments(Device device, OpcUaSettings settings) => new(
        // SDS-OPC-37 — Endpoint URL and mapped security mode
        settings.EndpointUrl,
        OpcUaMapper.ToMessageSecurityMode(settings.SecurityMode),
        // SDS-OPC-39 — Session name Scada.{Device.Name}
        $"Scada.{device.Name}",
        // SDS-OPC-38 — Session timeout in milliseconds
        TimeSpan.FromMilliseconds(settings.SessionTimeout),
        // SDS-OPC-306 — Host name check on, the builder default is off
        CheckDomain: true,
        // SDS-EMAP-10, SDS-CMP-12 — Basic256 policy when configured, else null
        SecurityPolicyUri: settings.SecurityPolicy == OpcUaSecurityPolicy.Basic256 ? SecurityPolicies.Basic256 : null);
}
