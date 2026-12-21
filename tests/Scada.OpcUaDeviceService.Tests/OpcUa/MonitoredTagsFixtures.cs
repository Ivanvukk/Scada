using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Opc.Ua;
using Opc.Ua.Client.Subscriptions;
using Opc.Ua.Client.Subscriptions.MonitoredItems;
using Scada.Domain.Tags;
using Scada.OpcUaDeviceService.Messaging;
using Scada.OpcUaDeviceService.OpcUa;
using Scada.OpcUaDeviceService.Processing;
using Scada.OpcUaDeviceService.Tests.Fakes;
using static Scada.OpcUaDeviceService.Tests.Fakes.NodeFixtures;

namespace Scada.OpcUaDeviceService.Tests.OpcUa;

/// <summary>
/// Helpers shared by the <see cref="MonitoredTags"/> test classes.
/// </summary>
internal static class MonitoredTagsFixtures
{
    internal static MonitoredTags CreateTags(TagValuePipeline pipeline, ILogger? logger = null, NamespaceTable? namespaceUris = null,
        IViewServiceSetClientMethods? views = null, IAttributeServiceSetClientMethods? attributes = null, bool readValueKinds = false)
        => new(namespaceUris ?? new NamespaceTable(), views ?? new FakeViewServices(), attributes ?? new FakeAttributeServices(), AnalogTypes,
            readValueKinds, null, string.Empty, pipeline, _ => { }, logger ?? NullLogger.Instance);

    internal static DataValueChange Change(Tag tag, DataValue value, Exception? nameFailure = null)
        => new(new FakeMonitoredItem(tag.Id.ToString(), nameFailure), value, null!);

    // The value processing is synchronous, so the returned task is complete once it returns.
    internal static ValueTask NotifyValues(PipelineFactory factory, MonitoredTags monitored, params DataValueChange[] changes)
    {
        monitored.ProcessValues(changes, 1, factory.Now, factory.Now);
        return ValueTask.CompletedTask;
    }

    internal static async Task<TagValueChanged> NextBad(PipelineFactory factory)
    {
        var batch = await factory.Publisher.NextBatchAsync();
        return Assert.Single(batch);
    }

    internal static Tag ValidTag() => new() { Id = Guid.NewGuid(), Name = "T", Address = "ns=2;s=Level", ScanRate = 250 };
}
