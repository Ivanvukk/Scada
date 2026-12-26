using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Scada.TagService.Messaging;
using Scada.TagService.Tags;

namespace Scada.TagService.Endpoints;

/// <summary>
/// The E77 devices, their Machine descriptions, and their actions for the Moulding faceplate.
/// </summary>
internal static class DeviceEndpoints
{
    /// <summary>Reason of an action to a device without a Machine description that holds an Interface.</summary>
    public const string NoInterfaceReason = "No Machine description with an Interface";

    /// <summary>Reason of an action whose device did not reply in time.</summary>
    public const string NoReplyReason = "no reply in time";

    /// <summary>Reason of an action whose outcome is unknown.</summary>
    public const string OutcomeUnknownReason = "Outcome unknown";

    private const string InterfaceProfileKey = "interfaceProfile";
    private const string Euromap77 = "Euromap77";
    private const string InterfacesKey = "interfaces";
    private const string NameKey = "name";

    /// <summary>Reason of a production release without a tag for the variable it writes.</summary>
    public const string NoReleaseTagReason = "No tag for ProductionReleasedByMES";

    private const string Imm2Mes = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#";
    private const string GeneralTypes = "http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#";

    // SDS-MLD-15, SDS-MLD-70 — Object paths of the action methods
    private const string ActiveJobValues = Imm2Mes + "Jobs/" + GeneralTypes + "ActiveJobValues";
    private const string MesStatus = Imm2Mes + "MachineMESStatus";
    private const string ProductionControl = MesStatus + "/" + GeneralTypes + "ProductionControl";
    private const string MachineConfiguration = Imm2Mes + "MachineConfiguration";

    private const string SetMesMessage = "SetMESMessage";
    private const string SetMachineTime = "SetMachineTime";

    // SDS-MLD-14, SDS-MLD-70 — The accepted method actions
    private static readonly Dictionary<string, (string ObjectPath, string MethodName)> MethodActions = new(StringComparer.Ordinal)
    {
        ["StartJob"] = (ActiveJobValues, "StartJob"),
        ["InterruptJob"] = (ActiveJobValues, "InterruptJob"),
        ["FinishJob"] = (ActiveJobValues, "FinishJob"),
        ["StopAtCycleEnd"] = (ActiveJobValues, "StopAtCycleEnd"),
        ["ResetJobCounters"] = (ActiveJobValues, "ResetJobCounters"),
        ["EnableAutomaticRun"] = (ProductionControl, "EnableAutomaticRun"),
        ["DisableAutomaticRun"] = (ProductionControl, "DisableAutomaticRun"),
        [SetMesMessage] = (MesStatus, GeneralTypes + SetMesMessage),
        ["ClearMESMessage"] = (MesStatus, GeneralTypes + "ClearMESMessage"),
        [SetMachineTime] = (MachineConfiguration, GeneralTypes + SetMachineTime),
    };

    // SDS-MLD-75 — Actions that write ProductionReleasedByMES, with the value
    private static readonly Dictionary<string, bool> ReleaseActions = new(StringComparer.Ordinal)
    {
        ["ReleaseProduction"] = true,
        ["WithdrawProductionRelease"] = false,
    };

    /// <summary>Maps the device endpoints.</summary>
    // SDS-MLD-04, SDS-MLD-06, SDS-MLD-14 — Map the device, Machine description, and action endpoints
    public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/devices", ListAsync);
        app.MapGet("/api/devices/{deviceId:guid}/machine-description", MachineDescriptionAsync);
        app.MapPost("/api/devices/{deviceId:guid}/actions/{action}", ActionAsync);
        return app;
    }

    // SDS-MLD-04 — Id and name of each E77 device, ordinal by name
    private static async Task<IResult> ListAsync(ManagementClient managementClient, CancellationToken cancellationToken)
    {
        var devices = await managementClient.GetDevicesAsync(cancellationToken);
        var result = new List<DeviceNameDto>(devices.Count);
        foreach (var device in devices)
        {
            if (IsEuromap77(device.Settings))
            {
                result.Add(new DeviceNameDto(device.Id, device.Name));
            }
        }

        result.Sort(static (a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
        return TypedResults.Ok(result);
    }

    // SDS-MLD-05 — Settings object with interfaceProfile Euromap77 ignoring case
    private static bool IsEuromap77(string settings)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(settings);
        }
        catch (JsonException)
        {
            return false;
        }

        return root is JsonObject settingsObject
            && settingsObject[InterfaceProfileKey] is JsonValue profile
            && profile.TryGetValue<string>(out var profileName)
            && string.Equals(profileName, Euromap77, StringComparison.OrdinalIgnoreCase);
    }

    // SDS-MLD-06 — Machine description content, or 404
    private static async Task<IResult> MachineDescriptionAsync(Guid deviceId, ManagementClient managementClient, CancellationToken cancellationToken)
    {
        var content = await managementClient.GetMachineDescriptionAsync(deviceId, cancellationToken);
        return content is { } found ? TypedResults.Ok(found) : TypedResults.NotFound();
    }

    // SDS-MLD-14, SDS-MLD-15, SDS-MLD-16, SDS-MLD-17, SDS-MLD-71 — Check the action, call the first Interface, answer the result
    private static async Task<IResult> ActionAsync(
        Guid deviceId,
        string action,
        MesMessageDto? message,
        ManagementClient managementClient,
        ActionCallClient callClient,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var isMethod = MethodActions.TryGetValue(action, out var method);
        if (!isMethod && !ReleaseActions.ContainsKey(action))
        {
            return TypedResults.Problem($"The action '{action}' is not known.", statusCode: StatusCodes.Status400BadRequest);
        }

        // SDS-MLD-71 — Message needs a text and a valid severity
        if (action == SetMesMessage && (string.IsNullOrWhiteSpace(message?.Message) || message.Severity is < 1 or > 1000))
        {
            return TypedResults.Problem("The message needs a text and a severity from 1 to 1000.", statusCode: StatusCodes.Status400BadRequest);
        }

        var content = await managementClient.GetMachineDescriptionAsync(deviceId, cancellationToken);
        if (FirstInterfaceName(content) is not { } interfaceName)
        {
            return TypedResults.Ok(new ActionResultDto(false, NoInterfaceReason));
        }

        if (!isMethod)
        {
            return TypedResults.Ok(await WriteReleaseAsync(
                deviceId, interfaceName, ReleaseActions[action], managementClient, callClient, timeProvider, cancellationToken));
        }

        IReadOnlyList<JsonNode?> inputs = action switch
        {
            SetMesMessage => [message!.Id ?? string.Empty, message.Message, message.Severity],
            SetMachineTime => MachineTime(timeProvider),
            _ => [],
        };
        var request = new MethodCallRequest(interfaceName, method.ObjectPath, method.MethodName, inputs, timeProvider.GetUtcNow().UtcDateTime);
        var reply = await callClient.CallAsync(deviceId, request, cancellationToken);
        return TypedResults.Ok(ToResult(reply));
    }

    // SDS-MLD-72 — UTC time and time zone offset of the host
    private static JsonNode?[] MachineTime(TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();
        var zone = timeProvider.LocalTimeZone;
        return
        [
            now.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            new JsonObject
            {
                ["Offset"] = (int)zone.GetUtcOffset(now).TotalMinutes,
                ["DaylightSavingInOffset"] = zone.IsDaylightSavingTime(now),
            },
        ];
    }

    // SDS-MLD-75, SDS-MLD-76 — Write the first tag by name on ProductionReleasedByMES
    private static async Task<ActionResultDto> WriteReleaseAsync(
        Guid deviceId,
        string interfaceName,
        bool released,
        ManagementClient managementClient,
        ActionCallClient callClient,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var address = $"imm={interfaceName}/{ProductionControl}/{GeneralTypes}ProductionReleasedByMES";
        var tag = (await managementClient.GetTagsAsync(cancellationToken))
            .Where(t => t.DeviceId == deviceId && string.Equals(t.Address, address, StringComparison.Ordinal))
            .MinBy(t => t.Name, StringComparer.Ordinal);
        if (tag is null)
        {
            return new ActionResultDto(false, NoReleaseTagReason);
        }

        var request = new WriteValueRequest(tag.Id, released, timeProvider.GetUtcNow().UtcDateTime);
        return ToResult(await callClient.WriteAsync(deviceId, request, cancellationToken));
    }

    // SDS-MLD-15, SDS-MLD-16 — interfaces[0].name of the Machine description
    private static string? FirstInterfaceName(JsonElement? content) =>
        content is { ValueKind: JsonValueKind.Object } description
        && description.TryGetProperty(InterfacesKey, out var interfaces)
        && interfaces.ValueKind == JsonValueKind.Array
        && interfaces.GetArrayLength() > 0
        && interfaces[0].ValueKind == JsonValueKind.Object
        && interfaces[0].TryGetProperty(NameKey, out var name)
        && name.ValueKind == JsonValueKind.String
            ? name.GetString()
            : null;

    // SDS-MLD-18, SDS-MLD-19, SDS-MLD-20, SDS-MLD-21, SDS-MLD-22, SDS-MLD-23 — Action result from the reply
    private static ActionResultDto ToResult(MethodCallResponse? reply) => reply switch
    {
        null => new ActionResultDto(false, NoReplyReason),
        { Result: MethodCallResult.ServerStatus, StatusCode: 0 } => new ActionResultDto(true, null),
        { Result: MethodCallResult.ServerStatus, StatusCode: { } statusCode } =>
            new ActionResultDto(false, string.Create(CultureInfo.InvariantCulture, $"Bad status 0x{statusCode:X8}")),
        { Result: MethodCallResult.Rejected, Reason: { } reason } when Enum.IsDefined(reason) =>
            new ActionResultDto(false, "Rejected: " + reason.ToString()),
        { Result: MethodCallResult.OutcomeUnknown } => new ActionResultDto(false, OutcomeUnknownReason),
        _ => throw new InvalidOperationException(
            $"The method call reply has result {(int)reply.Result}, statusCode {reply.StatusCode}, and reason {(int?)reply.Reason}, which the contract does not define."),
    };

    // SDS-MLD-77 — Action result from a write reply
    private static ActionResultDto ToResult(WriteValueResponse? reply) => reply switch
    {
        null => new ActionResultDto(false, NoReplyReason),
        { Result: WriteResult.ServerStatus, StatusCode: 0 } => new ActionResultDto(true, null),
        { Result: WriteResult.ServerStatus, StatusCode: { } statusCode } =>
            new ActionResultDto(false, string.Create(CultureInfo.InvariantCulture, $"Bad status 0x{statusCode:X8}")),
        { Result: WriteResult.Rejected, Reason: { } reason } when Enum.IsDefined(reason) =>
            new ActionResultDto(false, "Rejected: " + reason.ToString()),
        { Result: WriteResult.OutcomeUnknown } => new ActionResultDto(false, OutcomeUnknownReason),
        _ => throw new InvalidOperationException(
            $"The write reply has result {(int)reply.Result}, statusCode {reply.StatusCode}, and reason {(int?)reply.Reason}, which the contract does not define."),
    };

    /// <summary>Body of the action SetMESMessage.</summary>
    /// <param name="Id">Id of the message, empty when missing.</param>
    /// <param name="Message">Text of the message.</param>
    /// <param name="Severity">Severity of the message, 1 to 1000.</param>
    // SDS-MLD-71 — Message needs a text and a valid severity
    private sealed record MesMessageDto(string? Id, string? Message, int Severity);

    /// <summary>One entry of the device list: id and name.</summary>
    /// <param name="Id">Id of the device.</param>
    /// <param name="Name">Name of the device.</param>
    private sealed record DeviceNameDto(Guid Id, string Name);

    /// <summary>Result of one action.</summary>
    /// <param name="Accepted">Whether the machine accepted the action.</param>
    /// <param name="Reason">Why the action failed, or <c>null</c> when accepted.</param>
    // SDS-MLD-17 — Action answer accepted and reason
    private sealed record ActionResultDto(bool Accepted, string? Reason);
}
