// SDS-PUI-09 — Every shown text in English
export const texts = {
  appTitle: "SCADA production",
  tabs: {
    // SDS-JOB-81 — Name of the Jobs tab
    jobs: "Jobs",
    // SDS-PUI-07 — Name of the Tag watch tab
    tagWatch: "Tag watch",
    // SDS-PUI-07 — Name of the Moulding tab
    moulding: "Moulding",
  },
  // SDS-PUI-18 — Message that the JobService cannot be reached
  jobServiceUnreachable: "The JobService cannot be reached.",
  // SDS-PUI-19 — Text of the request-failed toast
  requestFailed: "The request failed.",
  /** Text of one rejection of the job form from its field label and message. */
  itemError: (item: string, message: string) => `${item}: ${message}`,
  yes: "Yes",
  no: "No",
  actions: "Actions",
  edit: "Edit",
  delete: "Delete",
  save: "Save",
  cancel: "Cancel",
  refresh: "Refresh",
  // SDS-JOB-166 — Send day action
  sendDay: "Send day",
  // SDS-JOB-149 — Header of the Start column
  jobStart: "Start",
  // SDS-JOB-156 — Recipes cannot be read
  recipesNotAvailable: "Recipes not available",
  // SDS-JOB-81 — Texts of the Jobs tab
  jobList: "Jobs",
  jobNew: "New job",
  jobEdit: "Edit job",
  jobDetails: "Job",
  jobItems: {
    deviceId: "Device",
    plannedDay: "Planned day",
    plannedStart: "Planned start",
    jobName: "Job name",
    jobDescription: "Job description",
    customerName: "Customer name",
    productionDatasetName: "Production dataset name",
    productionDatasetDescription: "Production dataset description",
    material: "Material",
    productName: "Product name",
    productDescription: "Product description",
    continueAtJobEnd: "Continue at job end",
    nominalParts: "Nominal parts",
    nominalBoxParts: "Nominal box parts",
    expectedCycleTime: "Expected cycle time",
    mouldId: "Mould ID",
    numCavities: "Number of cavities",
  },
  jobSendState: "Send state",
  jobDay: "Day",
  previousDay: "Previous day",
  nextDay: "Next day",
  send: "Send",
  close: "Close",
  sending: "Sending…",
  loading: "Loading…",
  noJobs: "No jobs",
  // SDS-JOB-178, SDS-JOB-179 — Texts of the Progress column
  jobProgress: "Progress",
  goodParts: (parts: string, nominal: number) => `${parts} of ${nominal} good parts`,
  badParts: (parts: string) => `${parts} bad parts`,
  progressNotAvailable: "Progress not available",
  // SDS-JOB-205 — Run states shown in the Progress column
  runStarting: "Starting",
  runFinished: "Finished",
  runStopped: "Stopped",
  // SDS-JOB-202 — Texts of the job queues
  queueSwitch: (device: string) => `Run jobs automatically: ${device}`,
  queueRuns: (jobName: string) => `Runs ${jobName}`,
  queueWaitsForMachine: "Waits until the machine finishes its active job",
  queuesNotAvailable: "Automatic run not available",
  startNextJob: "Start next job",
  jobStateDetail: (state: string, detail: string) => `${state}: ${detail}`,
  deleteJobTitle: "Delete job",
  deleteJobQuestion: (name: string) => `Delete the job "${name}"?`,
  // SDS-TWT-35 — Texts of the Tag watch view
  addTag: "Add tag",
  tagName: "Tag name",
  currentValue: "Current value",
  lastUpdate: "Time of last update",
  remove: "Remove",
  badQuality: "Bad quality",
  noValue: "No value",
  tagNotFound: "Tag not found",
  noWatchedTags: "No watched tags",
  watchListFull: "At most 100 watched tags",
  // SDS-TWT-39 — Message that the TagService cannot be reached
  tagServiceUnreachable: "The TagService cannot be reached.",
  // SDS-MLD-30 — Faceplate without a Machine description or Interface
  noMachineDescription: "No Machine description",
  // SDS-MLD-36 — Field without a field tag
  noTag: "No tag",
  // SDS-MLD-32, SDS-MLD-59 — Faceplate section headings
  faceplateSections: {
    status: "Status",
    jobCounters: "Job counters",
    activeJob: "Active job",
    jobInPreparation: "Job in preparation",
    messages: "Messages",
    users: "Users",
    identification: "Identification",
    configuration: "Configuration",
    otherData: "Other data",
  },
  // SDS-MLD-40 — Labels of the faceplate buttons
  faceplateActions: {
    startJob: "Start job",
    interruptJob: "Interrupt job",
    finishJob: "Finish job",
    stopAtCycleEnd: "Stop at cycle end",
    resetJobCounters: "Reset job counters",
    // SDS-MLD-86 — Labels of the MES function buttons
    enableAutomaticRun: "Enable automatic run",
    disableAutomaticRun: "Disable automatic run",
    releaseProduction: "Release production",
    withdrawProductionRelease: "Withdraw production release",
    setMessage: "Send message",
    clearMessage: "Clear message",
    setMachineTime: "Set clock",
  },
  // SDS-MLD-87 — Fields of the message form
  messageText: "Message",
  messageSeverity: "Severity (1 to 1000)",
  messageId: "Message ID",
  // SDS-MLD-81, SDS-MLD-82, SDS-MLD-83, SDS-MLD-84 — Texts of the latest events and alarms
  latestEvents: "Latest events",
  latestAlarms: "Latest alarms",
  recordTime: "Time",
  recordSeverity: "Severity",
  recordType: "Event type",
  recordMessage: "Message",
  alarmState: "State",
  alarmActive: "Active",
  alarmInactive: "Inactive",
  noEvents: "No events",
  noAlarms: "No alarms",
  eventServiceUnreachable: "The EventService cannot be reached.",
  alarmServiceUnreachable: "The AlarmService cannot be reached.",
  // SDS-MLD-57 — Accepted action result naming the action
  actionAccepted: (action: string) => `${action} accepted`,
  // SDS-MLD-57 — Failed action result naming the action and reason
  actionFailed: (action: string, reason: string) => `${action} failed: ${reason}`,
} as const;
