using System.Net;

namespace Scada.HealthProbe.Tests;

public sealed class LivenessProbeTests
{
    [Fact]
    [Trait("Requirement", "FDS-OPC-20.6")]
    [Trait("Requirement", "SDS-OPC-339")]
    public async Task Probe_exits_0_when_the_service_answers_Healthy()
    {
        using var client = Client(_ => Answer(HttpStatusCode.OK, "Healthy"));

        Assert.Equal(0, await LivenessProbe.RunAsync(client, LivenessProbe.LiveUri(null), CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "Unhealthy")]
    [InlineData(HttpStatusCode.OK, "Degraded")]
    [InlineData(HttpStatusCode.OK, "")]
    [InlineData(HttpStatusCode.NotFound, "Healthy")]
    [Trait("Requirement", "FDS-OPC-20.6")]
    [Trait("Requirement", "SDS-OPC-339")]
    public async Task Probe_exits_1_when_the_answer_is_not_Healthy(HttpStatusCode status, string body)
    {
        using var client = Client(_ => Answer(status, body));

        Assert.Equal(1, await LivenessProbe.RunAsync(client, LivenessProbe.LiveUri(null), CancellationToken.None));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.6")]
    [Trait("Requirement", "SDS-OPC-339")]
    public async Task Probe_exits_1_when_the_service_does_not_answer()
    {
        using var client = Client(_ => throw new HttpRequestException("Connection refused"));

        Assert.Equal(1, await LivenessProbe.RunAsync(client, LivenessProbe.LiveUri(null), CancellationToken.None));
    }

    [Fact]
    [Trait("Requirement", "FDS-OPC-20.6")]
    [Trait("Requirement", "SDS-OPC-339")]
    public async Task Probe_exits_1_when_the_answer_times_out()
    {
        using var client = Client(_ => throw new TaskCanceledException("The request timed out."));

        Assert.Equal(1, await LivenessProbe.RunAsync(client, LivenessProbe.LiveUri(null), CancellationToken.None));
    }

    [Fact]
    [Trait("Requirement", "SDS-OPC-339")]
    public void Probe_timeout_is_shorter_than_the_Compose_default_healthcheck_timeout_of_30_s()
    {
        Assert.True(LivenessProbe.Timeout < TimeSpan.FromSeconds(30));
    }

    [Theory]
    [InlineData(null, "http://localhost:8080/health/live")]
    [InlineData("", "http://localhost:8080/health/live")]
    [InlineData("8080", "http://localhost:8080/health/live")]
    [InlineData("5000;5001", "http://localhost:5000/health/live")]
    [InlineData("not-a-port", "http://localhost:8080/health/live")]
    [Trait("Requirement", "SDS-OPC-339")]
    public void Probe_calls_the_liveness_endpoint_on_localhost_on_the_first_HTTP_port(string? httpPorts, string expected)
    {
        Assert.Equal(new Uri(expected), LivenessProbe.LiveUri(httpPorts));
    }

    [Fact]
    [Trait("Requirement", "SDS-OPC-339")]
    public async Task Probe_requests_the_liveness_endpoint_and_not_readiness()
    {
        Uri? requested = null;
        using var client = Client(request =>
        {
            requested = request.RequestUri;
            return Answer(HttpStatusCode.OK, "Healthy");
        });

        await LivenessProbe.RunAsync(client, LivenessProbe.LiveUri("8080"), CancellationToken.None);

        Assert.Equal("/health/live", requested?.AbsolutePath);
    }

    private static HttpClient Client(Func<HttpRequestMessage, HttpResponseMessage> answer) => new(new StubHandler(answer));

    private static HttpResponseMessage Answer(HttpStatusCode status, string body) => new(status) { Content = new StringContent(body) };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }
}
