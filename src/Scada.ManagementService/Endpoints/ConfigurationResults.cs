using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scada.ManagementService.Requests;

namespace Scada.ManagementService.Endpoints;

/// <summary>
/// Results shared by the device, tag, and configuration endpoints.
/// </summary>
// SDS-CFG-71 — Shared results of the configuration endpoints
internal static class ConfigurationResults
{
    // SDS-CFG-23 — Errors listed in ValidationProblemDetails with status 422
    internal static IResult Unprocessable(ConfigurationErrors errors) =>
        Results.ValidationProblem(errors.ToDictionary(), statusCode: StatusCodes.Status422UnprocessableEntity);

    // SDS-CFG-19 — 404 ProblemDetails for a missing or archived device
    internal static IResult DeviceNotFound(Guid deviceId) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Device not found",
            detail: $"No device with id {deviceId} exists.");

    /// <summary>
    /// The <paramref name="item"/> error with <paramref name="message"/> of a save that violated the unique index
    /// <paramref name="indexName"/>, or null for any other failure.
    /// </summary>
    // SDS-CFG-27, SDS-CFG-47 — Name index violation as the name error
    internal static ConfigurationErrors? NameConflict(DbUpdateException exception, string indexName, string item, string message)
    {
        if (exception.InnerException is not PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
            || postgres.ConstraintName != indexName)
        {
            return null;
        }

        var errors = new ConfigurationErrors();
        errors.Add(item, message);
        return errors;
    }
}
