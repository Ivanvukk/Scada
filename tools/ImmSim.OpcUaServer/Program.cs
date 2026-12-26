using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using ImmSim.OpcUaServer.Beckhoff;
using ImmSim.OpcUaServer.Configuration;
using ImmSim.OpcUaServer.Server;
using Microsoft.Extensions.Logging;
using Opc.Ua;
using Opc.Ua.Configuration;

ServerOptions options;
try
{
    options = ServerOptions.Parse(args);
}
catch (Exception e) when (e is ArgumentException or FormatException or OverflowException)
{
    Console.Error.WriteLine(e.Message + Environment.NewLine + Environment.NewLine + ServerOptions.Usage);
    return 1;
}

// Beckhoff ships the native EventLogger library for Windows and TwinCAT/BSD only
if (options.AmsNetId is not null && !OperatingSystem.IsWindows() && !OperatingSystem.IsFreeBSD())
{
    Console.Error.WriteLine("The TwinCAT EventLogger library needs Windows or TwinCAT/BSD. Without them, only --simulate-event works.");
    return 1;
}

using var stop = new CancellationTokenSource();
void Stop(PosixSignalContext context)
{
    context.Cancel = true;
    stop.Cancel();
}

using var sigInt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);
using var sigTerm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);

var telemetry = DefaultTelemetry.Create(builder => builder
    .AddProvider(new ConsoleLoggerProvider())
    .SetMinimumLevel(LogLevel.Information)
    .AddFilter("Opc.Ua", LogLevel.Warning));
var logger = telemetry.LoggerFactory.CreateLogger("ImmSim");

var pki = Path.Combine(AppContext.BaseDirectory, "pki");
var application = new ApplicationInstance(telemetry) { ApplicationName = "ImmSim.OpcUaServer", ApplicationType = ApplicationType.Server };
await application
    .Build($"urn:{Dns.GetHostName()}:ImmSim.OpcUaServer", "urn:ImmSim.OpcUaServer")
    .AsServer([options.Endpoint])
    .AddUnsecurePolicyNone()
    .AddPolicy(MessageSecurityMode.SignAndEncrypt, SecurityPolicies.Basic256Sha256)
    .AddUserTokenPolicy(UserTokenType.Anonymous)
    // Clients use the job methods only when the server lists the Jobs facet
    .AddServerProfile("http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/Basic")
    .AddServerProfile("http://opcfoundation.org/UA-Profile/PlasticsRubber/IMM2MES/Server/Jobs")
    .AddSecurityConfiguration(
        [
            new CertificateIdentifier
            {
                StoreType = CertificateStoreType.Directory,
                StorePath = Path.Combine(pki, "own"),
                SubjectName = $"CN=ImmSim.OpcUaServer, DC={Dns.GetHostName()}",
                CertificateType = ObjectTypeIds.RsaSha256ApplicationCertificateType
            }
        ],
        pki)
    // Proof of concept only: every client certificate is accepted
    .SetAutoAcceptUntrustedCertificates(true)
    .CreateAsync();
if (!await application.CheckApplicationInstanceCertificatesAsync(silent: true))
{
    logger.LogCritical("The application certificate is invalid");
    return 1;
}

var server = new ImmSimServer(telemetry);
await application.StartAsync(server);
ServerMethods.Register(server.NodeManager, logger);
logger.LogInformation("OPC UA server listens on {Endpoint}. Press Ctrl+C to stop.", options.Endpoint);

var tasks = new List<Task>();
if (options.AmsNetId is { } amsNetId)
{
    tasks.Add(new AdsVariableBridge(server.NodeManager, amsNetId, options.AdsPort, logger).RunAsync(stop.Token));
    tasks.Add(new AdsEventBridge(server.NodeManager, amsNetId, options.EventClass, options.EventId, logger).RunAsync(stop.Token));
}

if (options.SimulateEvent)
{
    tasks.Add(SimulateEventsAsync(stop.Token));
}

try
{
    // A bridge ends only on cancellation or on a programming error; the latter must stop the server
    await await Task.WhenAny(tasks);
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    logger.LogInformation("Stopping");
}
catch (Exception e)
{
    logger.LogCritical(e, "The server stops because of an unexpected error");
    return 1;
}
finally
{
    await application.StopAsync();
}

return 0;

// Repeats the sample, so that a client that connects later also gets one
async Task SimulateEventsAsync(CancellationToken cancellationToken)
{
    for (var cycle = 1; ; cycle++)
    {
        // Same layout as the PLC message
        server.NodeManager.FireCycleParameterEvent(JsonSerializer.SerializeToElement(new
        {
            baseEventData = new
            {
                eventType = "nsu=urn:immsimulation:imm;i=1100",
                sourceNode = "nsu=urn:immsimulation:imm;i=1000",
                severity = 100,
                message = "Cycle finished"
            },
            customEventData = new Dictionary<string, object>
            {
                ["AverageCycleTime"] = new { value = 20500.0 },
                ["BoxBadPartsCounter"] = new { value = 0 },
                ["BoxCycleCounter"] = new { value = cycle },
                ["BoxGoodPartsCounter"] = new { value = cycle * 2 },
                ["BoxId"] = new { value = "BOX-1" },
                ["BoxPartsCounter"] = new { value = cycle * 2 },
                ["BoxTestSamplesCounter"] = new { value = 0 },
                ["CavityCycleQuality"] = new { value = new[] { 1, 1 } },
                ["CurrentLotName"] = new { value = "LOT-1" },
                ["CycleQuality"] = new { value = 0 },
                ["CycleTime"] = new { value = 20450.0 },
                ["JobBadPartsCounter"] = new { value = 0 },
                ["JobCycleCounter"] = new { value = cycle },
                ["JobGoodPartsCounter"] = new { value = cycle * 2 },
                ["JobName"] = new { value = "JOB-1" },
                ["JobPartsCounter"] = new { value = cycle * 2 },
                ["JobStatus"] = new { value = 6 },
                ["JobTestSamplesCounter"] = new { value = 0 },
                ["MachineCycleCounter"] = new { value = 1000 + cycle },
                ["PartId"] = new { value = new[] { $"PART-{cycle}" } },
                ["InjectionTime"] = new { value = 1250.0 },
                ["PeakPressure"] = new { value = 870.5 },
                ["Cushion"] = new { value = 4.2 }
            }
        }));
        logger.LogInformation("Sample cycle parameter event {Cycle} sent", cycle);
        await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
    }
}
