using Microsoft.Extensions.Logging;
using Opc.Ua;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.OpcUa.Nodes;
using Scada.OpcUaDeviceService.Tests.Fakes;

namespace Scada.OpcUaDeviceService.Tests.OpcUa.Nodes;

public sealed class ComplexTypeLoaderTests
{
    [Fact]
    [Trait("Requirement", "FDS-OPC-20.11")]
    [Trait("Requirement", "SDS-OPC-329")]
    public void Structure_type_left_unloaded_is_logged_at_error_with_device_and_data_type()
    {
        var log = new ListLogger<OpcUaConnection>();
        var before = log.Entries.Count;
        var loaded = new ExpandedNodeId(NodeId.Parse("ns=3;i=1001"));
        var unloaded = new ExpandedNodeId(NodeId.Parse("ns=3;i=1002"));

        ComplexTypeLoader.ReportUnloadedStructureTypes([(loaded, "LoadedType"), (unloaded, "BrokenType")], id => id == loaded, log, "PLC_1");

        var (level, _, message) = Assert.Single(log.Entries.Skip(before));
        Assert.Equal(LogLevel.Error, level);
        Assert.Contains("BrokenType", message, StringComparison.Ordinal);
        Assert.Contains("PLC_1", message, StringComparison.Ordinal);
        var properties = Assert.Single(log.Properties.Skip(before));
        Assert.Contains(properties, p => p.Key == "DataTypeName" && Equals(p.Value, "BrokenType"));
        Assert.Contains(properties, p => p.Key == "DeviceName" && Equals(p.Value, "PLC_1"));
    }
}
