using System.Globalization;
using System.Threading.Channels;
using ImmSim.OpcUaServer.Configuration;
using ImmSim.OpcUaServer.Server;
using Microsoft.Extensions.Logging;
using Opc.Ua;
using TwinCAT.Ads;

namespace ImmSim.OpcUaServer.Beckhoff;

/// <summary>Copies the mapped PLC symbols to the machine variables, and client writes and method calls to the PLC.</summary>
internal sealed class AdsVariableBridge(ImmSimNodeManager nodes, AmsNetId amsNetId, int adsPort, ILogger logger)
{
    // Every mapped PLC string is a STRING(80), and every mapped array is an ARRAY[0..0] of them
    private const int StringLength = 80;
    private const int ArrayLength = 1;
    private const int AdsTimeoutMs = 2000;
    private static readonly NotificationSettings OnChange = new(AdsTransMode.OnChange, 250, 0);
    private static readonly TimeSpan StatePollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    // The server never asks the PLC for what is marked as missing there
    private static readonly MethodMapping[] Methods = [.. NodeMappingConfig.Methods.Where(m => !m.MissingOnPlc)];

    // Null while the PLC is not connected
    private volatile AdsClient? _client;

    /// <summary>Keeps the bridge connected until cancellation.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        foreach (var mapping in NodeMappingConfig.Mappings.Where(m => m.Writable))
        {
            nodes.SetWriteHandler(mapping.BrowsePath, (value, ct) => WriteAsync(mapping, value, ct));
        }

        foreach (var mapping in Methods)
        {
            nodes.SetMethodHandler(mapping.BrowsePath, (inputs, ct) => CallAsync(mapping, inputs, ct));
        }

        logger.LogWarning("{Methods} methods are marked MissingOnPlc in NodeMappingConfig", NodeMappingConfig.Methods.Length - Methods.Length);

        while (true)
        {
            try
            {
                await RunSessionAsync(cancellationToken);
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("ADS connection to {AmsNetId}:{Port} is down, next attempt in {Delay} s: {Error}",
                    amsNetId, adsPort, ReconnectDelay.TotalSeconds, e.Message);
            }

            foreach (var mapping in NodeMappingConfig.Mappings)
            {
                nodes.UpdateStatus(mapping.BrowsePath, StatusCodes.BadNoCommunication);
            }

            await Task.Delay(ReconnectDelay, cancellationToken);
        }
    }

    private async Task RunSessionAsync(CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var client = new AdsClient();
        client.Timeout = AdsTimeoutMs;
        client.Connect(amsNetId, adsPort);
        await CheckStateAsync(client, cancellationToken);

        // The ADS callback only queues, so that slow OPC UA subscribers never hold up ADS
        var changes = Channel.CreateUnbounded<(NodeMapping Mapping, object Value)>();
        client.AdsNotificationEx += (_, e) => changes.Writer.TryWrite(((NodeMapping)e.UserData!, e.Value));
        client.AdsNotificationError += (_, e) => changes.Writer.TryComplete(e.Exception);
        // A download invalidates the notifications, so the session starts again
        client.AdsSymbolVersionChanged += (_, _) => changes.Writer.TryComplete(new InvalidOperationException("The PLC program has changed."));

        foreach (var mapping in NodeMappingConfig.Mappings)
        {
            var result = await client.AddDeviceNotificationExAsync(mapping.PlcSymbol, OnChange, mapping, mapping.PlcType,
                ArgumentsOf(mapping.PlcType), cancellationToken);
            if (result.ErrorCode == AdsErrorCode.DeviceSymbolNotFound)
            {
                logger.LogError("The PLC has no symbol {Symbol}, mapped to {BrowsePath}", mapping.PlcSymbol, mapping.BrowsePath);
                nodes.UpdateStatus(mapping.BrowsePath, StatusCodes.BadConfigurationError);
            }
            else if (result.Failed)
            {
                throw new AdsErrorException($"Subscribing to {mapping.PlcSymbol} failed.", result.ErrorCode);
            }
        }

        logger.LogInformation("ADS connected to {AmsNetId}:{Port}", amsNetId, adsPort);
        _client = client;
        var watch = WatchStateAsync(client, changes.Writer, stop.Token);
        try
        {
            await foreach (var (mapping, value) in changes.Reader.ReadAllAsync(cancellationToken))
            {
                nodes.UpdateValue(mapping.BrowsePath, value);
            }
        }
        finally
        {
            _client = null;
            await stop.CancelAsync();
            await watch;
        }
    }

    /// <summary>Gives the lengths that ADS needs for a string or an array of strings.</summary>
    private static int[]? ArgumentsOf(Type plcType)
        => plcType == typeof(string) ? [StringLength] : plcType == typeof(string[]) ? [StringLength, ArrayLength] : null;

    /// <summary>Ends the session when the PLC stops answering.</summary>
    private static async Task WatchStateAsync(AdsClient client, ChannelWriter<(NodeMapping, object)> changes, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(StatePollInterval, cancellationToken);
                await CheckStateAsync(client, cancellationToken);
            }
        }
        catch (Exception e)
        {
            changes.TryComplete(e);
        }
    }

    private static async Task CheckStateAsync(AdsClient client, CancellationToken cancellationToken)
    {
        var state = await client.ReadStateAsync(cancellationToken);
        if (state.Failed)
        {
            throw new AdsErrorException("The PLC does not answer.", state.ErrorCode);
        }
    }

    /// <summary>Writes one client value to the PLC. The client gets the result of the ADS write.</summary>
    private async Task<ServiceResult> WriteAsync(NodeMapping mapping, object? value, CancellationToken cancellationToken)
    {
        if (_client is not { } client)
        {
            return StatusCodes.BadNoCommunication;
        }

        if (value is null or string { Length: > StringLength })
        {
            return StatusCodes.BadOutOfRange;
        }

        try
        {
            var plcValue = Convert.ChangeType(value, mapping.PlcType, CultureInfo.InvariantCulture);
            var result = await client.WriteValueAsync(mapping.PlcSymbol, plcValue, cancellationToken);
            if (result.Succeeded)
            {
                logger.LogInformation("Client wrote {Symbol} = {Value}", mapping.PlcSymbol, plcValue);
                return ServiceResult.Good;
            }

            logger.LogError("Writing {Symbol} failed: {Error}", mapping.PlcSymbol, result.ErrorCode);
        }
        catch (OverflowException)
        {
            return StatusCodes.BadOutOfRange;
        }
        catch (Exception e)
        {
            logger.LogError(e, "Writing {Symbol} failed", mapping.PlcSymbol);
        }

        return StatusCodes.BadCommunicationError;
    }

    /// <summary>Calls one PLC method. The client gets the result of the ADS call.</summary>
    private async Task<ServiceResult> CallAsync(MethodMapping mapping, object?[] inputs, CancellationToken cancellationToken)
    {
        if (_client is not { } client)
        {
            return StatusCodes.BadNoCommunication;
        }

        // A PLC string has no null
        var plcInputs = inputs.Select(input => input ?? "").ToArray();
        if (plcInputs.Any(input => input is string { Length: > StringLength }
            || (input is string[] items && (items.Length != ArrayLength || items.Any(item => item is null or { Length: > StringLength })))))
        {
            return StatusCodes.BadOutOfRange;
        }

        try
        {
            var result = await client.InvokeRpcMethodAsync(mapping.PlcInstance, mapping.PlcMethod, plcInputs, cancellationToken);
            if (result.Succeeded)
            {
                logger.LogInformation("Client called {Instance}.{Method}, PLC returned {Value}", mapping.PlcInstance, mapping.PlcMethod, result.ReturnValue);
                return ServiceResult.Good;
            }

            logger.LogError("Calling {Instance}.{Method} failed: {Error}", mapping.PlcInstance, mapping.PlcMethod, result.ErrorCode);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Calling {Instance}.{Method} failed", mapping.PlcInstance, mapping.PlcMethod);
        }

        return StatusCodes.BadCommunicationError;
    }
}
