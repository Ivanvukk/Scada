using System.Text.Json;
using System.Text.Json.Nodes;
using Scada.JobService.Contracts;
using Scada.JobService.Devices;
using Scada.JobService.Messaging;

namespace Scada.JobService.Jobs;

/// <summary>
/// Reads the recipes of a device with the method GetProductionDatasetList of its first Interface.
/// </summary>
// SDS-JOB-145 — Reads recipes per request scope
internal sealed class RecipeReader(ManagementClient managementClient, JobCallClient callClient, TimeProvider timeProvider)
{
    /// <summary>Browse path of the ProductionDatasetLists object under the Interface.</summary>
    public const string ObjectPath =
        EuromapNamespaces.Imm2Mes + "ProductionDatasetManagement/" + EuromapNamespaces.GeneralTypes + "ProductionDatasetLists";

    /// <summary>BrowseName of the method that returns the recipes.</summary>
    public const string MethodName = "GetProductionDatasetList";

    private const string NameField = "Name";
    private const string DescriptionField = "Description";

    /// <summary>
    /// Returns the recipes of <paramref name="deviceId"/>, or <c>null</c> if they cannot be read.
    /// </summary>
    /// <param name="deviceId">Id of the device.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    // SDS-JOB-146 — Interface by the send checks, null on a failed check
    public async Task<IReadOnlyList<RecipeDto>?> ReadAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        var (interfaceName, _) = await JobSender.ResolveInterfaceAsync(managementClient, deviceId, cancellationToken);
        if (interfaceName is null)
        {
            return null;
        }

        // SDS-JOB-145 — GetProductionDatasetList with NameFilter and MouldId empty
        var request = new MethodCallRequest(
            interfaceName, ObjectPath, MethodName, [JsonValue.Create(string.Empty), JsonValue.Create(string.Empty)], timeProvider.GetUtcNow().UtcDateTime);
        var outcome = await callClient.CallAsync(deviceId, request, cancellationToken);

        // SDS-JOB-146, SDS-JOB-148 — Null unless ServerStatus 0 with a first output
        if (outcome.Reply is not { Result: MethodCallResult.ServerStatus, StatusCode: 0, Outputs: [{ } list, ..] })
        {
            return null;
        }

        return ToRecipes(list);
    }

    // SDS-JOB-147 — Name and Description of each list element
    private static List<RecipeDto> ToRecipes(JsonNode list)
    {
        if (list is not JsonArray elements)
        {
            throw new InvalidOperationException($"The output ProductionDatasetList is {list.GetValueKind()}, not a JSON array.");
        }

        var recipes = new List<RecipeDto>(elements.Count);
        foreach (var element in elements)
        {
            recipes.Add(new RecipeDto(Text(element, NameField), Text(element, DescriptionField)));
        }

        return recipes;
    }

    // SDS-JOB-147 — A string member of a list element, otherwise fail
    private static string Text(JsonNode? element, string field) =>
        element is JsonObject fields && fields[field] is JsonValue value && value.GetValueKind() == JsonValueKind.String
            ? value.GetValue<string>()
            : throw new InvalidOperationException($"A ProductionDatasetList element has no string member {field}.");
}
