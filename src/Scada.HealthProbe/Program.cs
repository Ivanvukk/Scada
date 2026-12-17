using Scada.HealthProbe;

// SDS-OPC-339 — Exit code of the liveness probe
using var client = new HttpClient { Timeout = LivenessProbe.Timeout };
return await LivenessProbe.RunAsync(client, LivenessProbe.LiveUri(Environment.GetEnvironmentVariable(LivenessProbe.HttpPortsVariable)), CancellationToken.None);
