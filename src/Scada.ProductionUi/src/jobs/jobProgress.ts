import { enumOf, euromapEnumTexts } from "../api/enums";
import { getTags, getTagValues, type TagDto, type TagValueDto } from "../api/tagsApi";
import type { JobDto } from "../api/types";
import { useApiLoad } from "@scada/ui-shared";
import { texts } from "../texts";
import { usePoll } from "../usePoll";

const jobs = "http://opcfoundation.org/UA/PlasticsRubber/IMM2MES/#Jobs/";
const generalTypes = "http://opcfoundation.org/UA/PlasticsRubber/GeneralTypes/#";
const activeJobName = `${jobs}${generalTypes}ActiveJob/${generalTypes}JobName`;
const activeJobValue = (name: string) => `${jobs}${generalTypes}ActiveJobValues/${generalTypes}${name}`;

/** Tag ids of the active job of one machine. */
interface ProgressTags {
  jobName: string;
  jobStatus?: string;
  goodParts?: string;
  badParts?: string;
}

/** Tags of the active job per device, all below one Interface. */
// SDS-JOB-177 — First JobName tag by name gives the Interface
export function progressTags(tags: readonly TagDto[], deviceIds: ReadonlySet<string>): Map<string, ProgressTags> {
  const found = new Map<string, ProgressTags>();
  for (const tag of tags) {
    if (!deviceIds.has(tag.deviceId) || found.has(tag.deviceId) || !tag.address.endsWith(`/${activeJobName}`)) {
      continue;
    }
    const prefix = tag.address.slice(0, -activeJobName.length);
    const idOf = (name: string) =>
      tags.find((other) => other.deviceId === tag.deviceId && other.address === prefix + activeJobValue(name))?.id;
    found.set(tag.deviceId, {
      jobName: tag.id,
      jobStatus: idOf("JobStatus"),
      goodParts: idOf("JobGoodPartsCounter"),
      badParts: idOf("JobBadPartsCounter"),
    });
  }
  return found;
}

/** Shown progress of a job, empty while its machine reports another active job. */
// SDS-JOB-178 — Status text and counters of the active job by name
export function progressText(job: JobDto, tags: ProgressTags | undefined, values: readonly TagValueDto[]): string {
  const good = (id: string | undefined): unknown => values.find((value) => value.tagId === id && value.quality === 0)?.value;
  if (job.sendState !== 1 || tags === undefined || good(tags.jobName) !== job.jobName) {
    return "";
  }
  const parts: string[] = [];
  const status = enumOf(good(tags.jobStatus));
  if (status !== undefined) {
    parts.push(euromapEnumTexts["Jobs/ActiveJobValues/JobStatus"][status.number] ?? String(status.number));
  }
  const goodParts = good(tags.goodParts);
  if (goodParts !== undefined) {
    parts.push(texts.goodParts(String(goodParts), job.nominalParts));
  }
  const badParts = good(tags.badParts);
  if (badParts !== undefined) {
    parts.push(texts.badParts(String(badParts)));
  }
  return parts.join(", ");
}

/** Progress text of each job of the table, refreshed every 1 s while a sent job is shown. */
// SDS-JOB-176, SDS-JOB-179 — Tags once, values every 1000 ms, failure text
export function useJobProgress(shown: readonly JobDto[] | undefined): (job: JobDto) => string {
  const devices = new Set((shown ?? []).filter((job) => job.sendState === 1).map((job) => job.deviceId));
  const deviceKey = [...devices].sort().join(" ");
  const tagsLoad = useApiLoad(() => (devices.size === 0 ? undefined : getTags()), [deviceKey]);
  const tags = tagsLoad.result?.kind === "ok" ? progressTags(tagsLoad.result.value, devices) : undefined;
  const ids = [...(tags?.values() ?? [])].flatMap((entry) => Object.values(entry).filter((id) => id !== undefined));
  const poll = usePoll(ids.length === 0 ? undefined : () => getTagValues(ids), ids.join(" "));
  const failed = poll.failure !== undefined || (tagsLoad.result !== undefined && tagsLoad.result.kind !== "ok");

  return (job) => {
    // SDS-JOB-205 — Run state before, or without, the live progress
    if (job.runState === 1 || job.runState === 3) {
      return job.runState === 1 ? texts.runStarting : texts.runFinished;
    }
    if (failed) {
      return job.sendState === 1 ? texts.progressNotAvailable : "";
    }
    return progressText(job, tags?.get(job.deviceId), poll.value ?? []) || (job.runState === 4 ? texts.runStopped : "");
  };
}
