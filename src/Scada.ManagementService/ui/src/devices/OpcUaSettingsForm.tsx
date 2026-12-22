import {
  Dropdown,
  Field,
  InfoLabel,
  Input,
  Option,
  Switch,
  type LabelProps,
} from "@fluentui/react-components";
import type { ReactNode } from "react";
import { texts } from "../texts";

/** Settings item of the OPC UA settings, by its camelCase JSON name. */
export type OpcUaSettingsItem = keyof typeof texts.settingsItems;

/** Settings as a JSON object: the offered items and any other stored properties. */
export type SettingsObject = Record<string, unknown>;

/** Props of {@link OpcUaSettingsForm}. */
export interface OpcUaSettingsFormProps {
  /** Current settings object. */
  value: SettingsObject;
  /** Settings object of the stored device, on edit. Its missing items keep the Default option. */
  stored?: SettingsObject;
  /** Default value of each item, shown for a missing item. */
  defaults: SettingsObject;
  onChange: (value: SettingsObject) => void;
}

type ChoiceItem = "securityMode" | "securityPolicy" | "interfaceProfile" | "discardOldest";
type NumberItem = "publishingInterval" | "sessionTimeout" | "silenceLimit" | "queueSize";

// SDS-UI-96 — Allowed values of each Dropdown item, with their names
const choices: Record<ChoiceItem, [value: unknown, name: string][]> = {
  securityMode: [
    ["None", "None"],
    ["Sign", "Sign"],
    ["SignAndEncrypt", "SignAndEncrypt"],
  ],
  securityPolicy: [
    [null, texts.settingsNotSet],
    ["Basic256", "Basic256"],
  ],
  interfaceProfile: [
    ["None", "None"],
    ["Euromap77", "Euromap77"],
  ],
  discardOldest: [
    [null, texts.settingsNotSet],
    [true, texts.yes],
    [false, texts.no],
  ],
};

/** Option value of the Default option, which no JSON-encoded choice can equal. */
const defaultOption = "default";

/** Shown name of a settings value. */
// SDS-UI-136 — Exported for DeviceDetailPage value texts
export function nameOf(item: OpcUaSettingsItem, value: unknown): string {
  if (item in choices) {
    const choice = choices[item as ChoiceItem].find(([candidate]) => candidate === value);
    if (choice !== undefined) {
      return choice[1];
    }
  }
  if (typeof value === "boolean") {
    return value ? texts.switchOn : texts.switchOff;
  }
  return value === null || value === undefined || value === "" ? texts.settingsNotSet : String(value);
}

/** "Default (<value>)" text of a settings item missing from the stored JSON. */
// SDS-UI-99, SDS-UI-139 — Default text shared with DeviceDetailPage
export function defaultTextOf(item: OpcUaSettingsItem, defaults: SettingsObject): string {
  return texts.settingsDefault(nameOf(item, defaults[item]));
}

/** Copy of the settings with the item set, or without it when value is undefined. */
// SDS-UI-100 — Copy keeps every other stored property unchanged
function withItem(settings: SettingsObject, item: OpcUaSettingsItem, value: unknown): SettingsObject {
  const next = { ...settings };
  if (value === undefined) {
    delete next[item];
  } else {
    next[item] = value;
  }
  return next;
}

/** Controls for the settings items of an OPC UA device, each labelled with its help popup. */
// SDS-UI-96 — Controls of layout guide section 6, in that order
export function OpcUaSettingsForm({ value, stored, defaults, onChange }: OpcUaSettingsFormProps) {
  const set = (item: OpcUaSettingsItem, itemValue: unknown) => onChange(withItem(value, item, itemValue));
  const missing = (item: OpcUaSettingsItem) => !(item in value);
  // SDS-UI-99 — Default (<value>) text of a missing item
  const defaultText = (item: OpcUaSettingsItem) => defaultTextOf(item, defaults);

  // SDS-UI-97 — InfoLabel with the help popup of the item
  const field = (item: OpcUaSettingsItem, control: ReactNode, hint?: string) => (
    <Field
      key={item}
      hint={hint}
      label={{
        children: (_: unknown, labelProps: LabelProps) => (
          <InfoLabel {...labelProps} info={texts.settingsHelp[item]}>
            {texts.settingsItems[item]}
          </InfoLabel>
        ),
      }}
    >
      {control}
    </Field>
  );

  // SDS-UI-96, SDS-UI-99 — Input, empty means the item is not set
  const textInput = (item: "endpointUrl" | NumberItem) =>
    field(
      item,
      <Input
        type={item === "endpointUrl" ? "text" : "number"}
        value={missing(item) || value[item] === null ? "" : String(value[item])}
        placeholder={defaultText(item)}
        onChange={(_, data) => {
          if (data.value === "") {
            set(item, undefined);
          } else {
            set(item, item === "endpointUrl" ? data.value : Number(data.value));
          }
        }}
      />,
    );

  // SDS-UI-96, SDS-UI-99 — Dropdown of allowed values, Default option while unset
  const dropdown = (item: ChoiceItem) => {
    const offerDefault = missing(item) || (stored !== undefined && !(item in stored));
    const selected = missing(item)
      ? defaultOption
      : JSON.stringify(choices[item].find(([candidate]) => candidate === value[item])?.[0]);
    return field(
      item,
      <Dropdown
        value={missing(item) ? defaultText(item) : nameOf(item, value[item])}
        selectedOptions={selected === undefined ? [] : [selected]}
        onOptionSelect={(_, data) => {
          if (data.optionValue !== undefined) {
            set(item, data.optionValue === defaultOption ? undefined : JSON.parse(data.optionValue));
          }
        }}
      >
        {offerDefault && <Option value={defaultOption}>{defaultText(item)}</Option>}
        {choices[item].map(([choice, name]) => (
          <Option key={name} value={JSON.stringify(choice)}>
            {name}
          </Option>
        ))}
      </Dropdown>,
    );
  };

  // SDS-UI-96, SDS-UI-99, SDS-UI-175 — Switch, shows the default while unset
  const switchField = (item: "autoAcceptUntrustedCertificates" | "reconnectOnFailedDiscovery") =>
    field(
      item,
      <Switch
        checked={(missing(item) ? defaults[item] : value[item]) === true}
        onChange={(_, data) => set(item, data.checked)}
      />,
      missing(item) ? defaultText(item) : undefined,
    );

  return (
    <>
      {textInput("endpointUrl")}
      {dropdown("securityMode")}
      {dropdown("securityPolicy")}
      {dropdown("interfaceProfile")}
      {switchField("reconnectOnFailedDiscovery")}
      {textInput("publishingInterval")}
      {textInput("sessionTimeout")}
      {textInput("silenceLimit")}
      {textInput("queueSize")}
      {switchField("autoAcceptUntrustedCertificates")}
      {dropdown("discardOldest")}
    </>
  );
}
