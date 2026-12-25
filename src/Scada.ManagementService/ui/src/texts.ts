// SDS-UI-04 — Every English text shown by the application
export const texts = {
  appTitle: "SCADA configuration",
  deviceList: "Devices",
  deviceNew: "New device",
  deviceDetails: "Device",
  deviceEdit: "Edit device",
  tagList: "Tags",
  tagNew: "New tag",
  tagDetails: "Tag",
  tagEdit: "Edit tag",
  tabs: {
    devices: "Devices",
    tags: "Tags",
  },
  backToDevices: "Back to devices",
  backToTags: "Back to tags",
  chooseDeviceType: "Choose a device type",
  deviceTypeDescriptions: {
    0: "Simulated values for tests and demos",
    1: "OPC UA server over TCP",
    2: "Modbus TCP device",
  } as Readonly<Record<number, string>>,
  noDeviceTypeChosen: "No device type chosen",
  change: "Change",
  choose: "Choose",
  deviceItems: {
    name: "Name",
    description: "Description",
    deviceType: "Device type",
    isEnabled: "Enabled",
    reconnectPeriod: "Reconnect period (ms)",
    authentication: "Authentication",
    credentialId: "Credential ID",
    settings: "Settings",
  },
  // SDS-UI-96 — Labels of the OPC UA settings items
  settingsItems: {
    endpointUrl: "Endpoint URL",
    securityMode: "Security mode",
    securityPolicy: "Security policy",
    interfaceProfile: "Interface profile",
    // SDS-UI-176 — Label of reconnectOnFailedDiscovery
    reconnectOnFailedDiscovery: "Reconnect on failed discovery",
    publishingInterval: "Publishing interval (ms)",
    sessionTimeout: "Session timeout (ms)",
    silenceLimit: "Silence limit (ms)",
    queueSize: "Queue size",
    autoAcceptUntrustedCertificates: "Auto-accept untrusted certificates",
    discardOldest: "Discard oldest",
  },
  // SDS-UI-97 — Help of each settings item, mirrors OpcUaSettings.Validate
  settingsHelp: {
    endpointUrl:
      "Address of the OPC UA server. Values: an absolute URL with the scheme opc.tcp, https, opc.https, or opc.wss, for example opc.tcp://host:4840. Default: none, it must be set.",
    securityMode:
      "Message security towards the server, the most secure matching endpoint is chosen. Values: None, Sign, SignAndEncrypt. Default: SignAndEncrypt.",
    securityPolicy:
      "Security policy of the secure channel, Not set keeps the policy of the chosen endpoint. Values: Not set, Basic256 (required by EUROMAP 77). Default: Not set.",
    interfaceProfile:
      "Companion specification the device follows. Values: None (general OPC UA), Euromap77 (injection moulding machine to MES). Default: None.",
    // SDS-UI-176 — Help of reconnectOnFailedDiscovery
    reconnectOnFailedDiscovery:
      "When the first discovery of a session fails, end the session so the next connection attempt repeats it. Turn off to keep reading tags without the Machine description and events. Values: On, Off. Default: On.",
    publishingInterval:
      "Interval at which the server sends subscription notifications. Values: a whole number greater than 0. Unit: ms. Default: 500.",
    sessionTimeout: "Timeout of the session with the server. Values: a whole number greater than 0. Unit: ms. Default: 60000.",
    silenceLimit:
      "Longest time without a notification or keep-alive from the server before the connection counts as lost. Values: a whole number greater than 1000 and greater than 2 × publishing interval. Unit: ms. Default: 2000.",
    queueSize:
      "Server queue size for every monitored item, empty keeps the server default. Values: a whole number from 0 to 4294967295. Default: Not set.",
    autoAcceptUntrustedCertificates:
      "Accepts untrusted server certificates automatically. Use only for development. Values: On, Off. Default: Off.",
    discardOldest:
      "Value that every monitored item queue drops when full. Values: Not set (server default), Yes (oldest value), No (newest value). Default: Not set.",
  },
  // SDS-UI-99 — Text of a missing settings item
  settingsDefault: (value: string) => `Default (${value})`,
  settingsNotSet: "Not set",
  switchOn: "On",
  switchOff: "Off",
  yes: "Yes",
  no: "No",
  actions: "Actions",
  edit: "Edit",
  delete: "Delete",
  save: "Save",
  cancel: "Cancel",
  previousPage: "Previous",
  nextPage: "Next",
  noDeviceStored: "No device is stored.",
  deviceNotFound: "The device does not exist.",
  deleteDeviceTitle: "Delete device",
  deleteDeviceQuestion: (name: string) => `Delete the device "${name}"?`,
  tagItems: {
    name: "Name",
    deviceId: "Device",
    description: "Description",
    tagType: "Tag type",
    dataAccess: "Data access",
    dataType: "Data type",
    isEnabled: "Enabled",
    address: "Address",
    engineeringUnit: "Engineering unit",
    rawMin: "Raw minimum",
    rawMax: "Raw maximum",
    scaledMin: "Scaled minimum",
    scaledMax: "Scaled maximum",
    decimalPlaces: "Decimal places",
    scanRate: "Scan rate (ms)",
    deadband: "Deadband",
  },
  tagDevice: "Device",
  allDevices: "All devices",
  // SDS-UI-135 — Device texts of the tag list, detail, and form
  deviceDeleted: "Device deleted",
  noDevice: "No device",
  noTagStored: "No tag is stored.",
  // SDS-UI-166 — List and Tree tabs of the tag list
  listView: "List",
  treeView: "Tree",
  tagNotFound: "The tag does not exist.",
  deleteTagTitle: "Delete tag",
  deleteTagQuestion: (name: string) => `Delete the tag "${name}"?`,
  configurationError: (item: string, message: string) => `${item}: ${message}`,
  requestInvalid: "The request is invalid.",
  configurationUnreachable: "The configuration cannot be reached.",
  requestFailed: "The request failed.",
  // SDS-UI-04, SDS-UI-148 — Texts of the Machine description section
  machineDescription: "Machine description",
  reportTime: "Report time",
  facets: "Facets",
  noMachineDescription: "No Machine description yet",
  refresh: "Refresh",
  // SDS-UI-164 — Create tag button of a variable leaf
  createTag: "Create tag",
  // SDS-UI-160 — Browse path syntax help of the tag address
  tagAddressHelp:
    "Browse path: imm=<interface name>/<namespace URI>#<BrowseName>/… An element without a namespace URI takes the namespace of the previous element.",
  // SDS-UI-145 — Labels of known identification items
  identificationItems: {
    manufacturer: "Manufacturer",
    model: "Model",
    serialNumber: "Serial number",
  } as Readonly<Record<string, string>>,
} as const;

/** Form field labels by item name, for ErrorSummary. */
// SDS-UI-138, SDS-UI-177 — Field labels passed to the shared ErrorSummary
export const errorLabels: Readonly<Record<string, string>> = {
  ...texts.settingsItems,
  ...texts.deviceItems,
  ...texts.tagItems,
};
