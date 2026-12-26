using System.Globalization;
using TwinCAT.Ads;

namespace ImmSim.OpcUaServer.Configuration;

/// <summary>Command line options of the server.</summary>
internal sealed record ServerOptions
{
    /// <summary>Usage text.</summary>
    public const string Usage = """
        ImmSim.OpcUaServer [options]

        Without options, the server connects to the TwinCAT on this machine.

          --event-class <guid>   Event class of the PLC cycle message in the TwinCAT EventLogger.
                                 Default: the class of the ImmSim PLC project.
          --event-id <number>    Event ID in that class. Default: 1. Other messages are only logged.
          --simulate-event       Send a sample cycle parameter event every 5 s. Runs without TwinCAT,
                                 unless --ams-net-id is given too.
          --ams-net-id <id>      AMS Net ID of the TwinCAT target. Default: this machine.
          --ads-port <port>      ADS port of the PLC. Default: 851.
          --endpoint <url>       OPC UA endpoint. Default: opc.tcp://localhost:4840.
        """;

    public bool SimulateEvent { get; private init; }

    /// <summary>The TwinCAT target, or null to run without TwinCAT.</summary>
    public AmsNetId? AmsNetId { get; private init; }
    public int AdsPort { get; private init; } = 851;
    public Guid EventClass { get; private init; } = Guid.Parse("909d89a9-6bcf-46ac-a180-a7aa85e6bf24");
    public uint EventId { get; private init; } = 1;
    public string Endpoint { get; private init; } = "opc.tcp://localhost:4840";

    /// <summary>Parses the command line.</summary>
    /// <exception cref="ArgumentException">An option is unknown or incomplete.</exception>
    /// <exception cref="FormatException">An option value is malformed.</exception>
    public static ServerOptions Parse(string[] args)
    {
        var options = new ServerOptions();
        for (var i = 0; i < args.Length; i++)
        {
            var name = args[i];
            string Value() => ++i < args.Length ? args[i] : throw new ArgumentException($"{name} needs a value.");
            options = name switch
            {
                "--simulate-event" => options with { SimulateEvent = true },
                "--ams-net-id" => options with { AmsNetId = TwinCAT.Ads.AmsNetId.Parse(Value()) },
                "--ads-port" => options with { AdsPort = int.Parse(Value(), CultureInfo.InvariantCulture) },
                "--event-class" => options with { EventClass = Guid.Parse(Value()) },
                "--event-id" => options with { EventId = uint.Parse(Value(), CultureInfo.InvariantCulture) },
                "--endpoint" => options with { Endpoint = Value() },
                _ => throw new ArgumentException($"Unknown option {name}.")
            };
        }

        return options.AmsNetId is null && !options.SimulateEvent
            ? options with { AmsNetId = TwinCAT.Ads.AmsNetId.LocalHost }
            : options;
    }
}
