namespace Scada.JobService.Requests;

/// <summary>
/// Results shared by the job endpoints, copied from the ManagementService.
/// </summary>
// SDS-JOB-112 — Own copy of ConfigurationResults
internal static class ConfigurationResults
{
    /// <summary>The 422 response that lists <paramref name="errors"/> in <c>ValidationProblemDetails</c>.</summary>
    internal static IResult Unprocessable(ConfigurationErrors errors) =>
        Results.ValidationProblem(errors.ToDictionary(), statusCode: StatusCodes.Status422UnprocessableEntity);
}
