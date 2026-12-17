using System.Text;
using Microsoft.AspNetCore.Http;
using Scada.ManagementService.Requests;

namespace Scada.ManagementService.Tests.Requests;

public sealed class ConfigurationRequestReaderTests
{
    private static Task<System.Text.Json.Nodes.JsonObject?> ReadAsync(string body)
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        return ConfigurationRequestReader.ReadAsync(context.Request, CancellationToken.None);
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.4")]
    [Trait("Requirement", "SDS-CFG-22")]
    public async Task Json_object_body_is_read()
    {
        var body = await ReadAsync("""{ "name": "PLC_01" }""");

        Assert.NotNull(body);
        Assert.Equal("PLC_01", body["name"]!.GetValue<string>());
    }

    [Theory]
    [Trait("Requirement", "FDS-CFG-05.4")]
    [Trait("Requirement", "SDS-CFG-22")]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("{ \"name\": ")]
    [InlineData("{ \"name\": \"a\", \"name\": \"b\" }")]
    public async Task Body_that_is_not_a_json_object_is_rejected(string text)
    {
        Assert.Null(await ReadAsync(text));
    }

    [Fact]
    [Trait("Requirement", "FDS-CFG-05.4")]
    [Trait("Requirement", "SDS-CFG-22")]
    public void Invalid_request_is_400_problem()
    {
        var result = ConfigurationRequestReader.InvalidRequest();

        var problem = Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
    }
}
