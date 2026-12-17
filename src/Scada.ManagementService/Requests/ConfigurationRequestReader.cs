using System.Text.Json;
using System.Text.Json.Nodes;

namespace Scada.ManagementService.Requests;

/// <summary>
/// Reads the body of a create or update request as a JSON object.
/// </summary>
// SDS-CFG-22 — Body read as JsonObject, otherwise 400 ProblemDetails
internal static class ConfigurationRequestReader
{
    // A JsonObject cannot hold two items with one name, so such a body is not a JSON object.
    private static readonly JsonDocumentOptions DocumentOptions = new() { AllowDuplicateProperties = false };

    /// <summary>Reads the body. Returns null if it is not a JSON object.</summary>
    public static async Task<JsonObject?> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var node = await JsonNode.ParseAsync(request.Body, documentOptions: DocumentOptions, cancellationToken: cancellationToken);
            return node as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The 400 response for a body that is not a JSON object.</summary>
    public static IResult InvalidRequest() =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status400BadRequest,
            title: "Invalid request",
            detail: "The request body is not a JSON object.");
}
