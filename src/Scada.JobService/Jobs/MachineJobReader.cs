using System.Text.Json;
using Scada.JobService.Devices;

namespace Scada.JobService.Jobs;

/// <summary>The active job as its machine reports it.</summary>
/// <param name="Status">JobStatus of OPC 40083.</param>
/// <param name="JobName">Name of the active job.</param>
/// <param name="MouldId">Mould id of the active job.</param>
/// <param name="Recipe">Production dataset name of the active job.</param>
/// <param name="InterfaceName">BrowseName of the Interface of the machine.</param>
// SDS-JOB-190 — Status, name, mould, and recipe of the active job
internal sealed record MachineJob(int Status, string JobName, string MouldId, string Recipe, string InterfaceName);

/// <summary>Tag ids of the active job on one Interface.</summary>
// SDS-JOB-190 — Tag ids with their Interface
internal sealed record MachineJobTags(string InterfaceName, Guid Status, Guid JobName, Guid MouldId, Guid Recipe);

/// <summary>
/// Result of one read: the active job, a failure that no later read can solve, or a cause why there is no value now.
/// </summary>
/// <param name="Job">The active job, or null.</param>
/// <param name="FailureReason">Reason that ends the job queue, or null.</param>
/// <param name="Unavailable">Failure of the read, or null.</param>
// SDS-JOB-190, SDS-JOB-191 — Active job, final failure, or no status now
internal readonly record struct MachineJobResult(MachineJob? Job, string? FailureReason, Exception? Unavailable);

/// <summary>
/// Reads the active job of a machine from the current tag values.
/// </summary>
internal sealed class MachineJobReader(ManagementClient managementClient, TagClient tagClient, JobQueueMemory memory)
{
    private const string ActiveJob = EuromapNamespaces.Imm2Mes + "Jobs/" + EuromapNamespaces.GeneralTypes + "ActiveJob/" + EuromapNamespaces.GeneralTypes;
    private const int GoodQuality = 0;

    /// <summary>Reads the active job of the device <paramref name="deviceId"/>.</summary>
    // SDS-JOB-191 — A failed request or missing value gives no status
    public async Task<MachineJobResult> ReadAsync(Guid deviceId, CancellationToken ct)
    {
        try
        {
            if (!memory.Tags.TryGetValue(deviceId, out var tags))
            {
                (tags, var failureReason) = await FindTagsAsync(deviceId, ct);
                if (tags is null)
                {
                    return new(null, failureReason, null);
                }

                memory.Tags[deviceId] = tags;
            }

            var values = await tagClient.GetValuesAsync([tags.Status, tags.JobName, tags.MouldId, tags.Recipe], ct);
            JsonElement Value(Guid tagId) => values.FirstOrDefault(v => v.TagId == tagId) is { Quality: GoodQuality } found
                ? found.Value
                : throw new HttpRequestException($"Tag {tagId} has no Good value.");
            return new(
                new(StatusOf(Value(tags.Status)), Text(Value(tags.JobName)), Text(Value(tags.MouldId)), Text(Value(tags.Recipe)), tags.InterfaceName),
                null,
                null);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            memory.Tags.TryRemove(deviceId, out _);
            return new(null, null, ex);
        }
    }

    // SDS-JOB-190 — First tag by name on each address of the Interface
    private async Task<(MachineJobTags? Tags, string? FailureReason)> FindTagsAsync(Guid deviceId, CancellationToken ct)
    {
        var (interfaceName, failureReason) = await JobSender.ResolveInterfaceAsync(managementClient, deviceId, ct);
        if (interfaceName is null)
        {
            return (null, failureReason);
        }

        var tags = await tagClient.GetTagsAsync(ct);
        string? missing = null;
        Guid Find(string path, string name)
        {
            var address = $"imm={interfaceName}/{path}{name}";
            if (tags.FirstOrDefault(t => t.DeviceId == deviceId && t.Address == address) is { } tag)
            {
                return tag.Id;
            }

            missing ??= $"No tag for {name}";
            return Guid.Empty;
        }

        var found = new MachineJobTags(
            interfaceName,
            Find(JobCallBuilder.ActiveJobValuesPath + "/" + EuromapNamespaces.GeneralTypes, "JobStatus"),
            Find(ActiveJob, "JobName"),
            Find(ActiveJob, "MouldId"),
            Find(ActiveJob, "ProductionDatasetName"));
        return missing is null ? (found, null) : (null, missing);
    }

    // SDS-JOB-190 — Enumeration as number, or as object with value
    private static int StatusOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.Object ? value.GetProperty("value").GetInt32() : value.GetInt32();

    // SDS-JOB-190 — Null String of OPC UA as empty text
    private static string Text(JsonElement value) => value.GetString() ?? string.Empty;
}
