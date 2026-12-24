import { MessageBar, MessageBarBody } from "@fluentui/react-components";
import { texts } from "../texts";

// SDS-UI-138, SDS-JOB-86 — Form field labels by item name
const labels: Readonly<Record<string, string>> = {
  ...texts.settingsItems,
  ...texts.deviceItems,
  ...texts.tagItems,
  ...texts.jobItems,
};

/** Lists every message of a configurationErrors result above a form. */
// SDS-UI-41 — Every reported message in an error MessageBar
export function ErrorSummary({ errors }: { errors: Record<string, string[]> | undefined }) {
  if (errors === undefined) {
    return null;
  }
  const entries = Object.entries(errors).flatMap(([item, messages]) => messages.map((message) => [item, message]));
  return (
    <MessageBar intent="error">
      <MessageBarBody>
        <ul>
          {entries.map(([item, message], index) => (
            // SDS-UI-138 — Field label, or the item name without a label
            <li key={index}>{texts.configurationError(Object.hasOwn(labels, item) ? labels[item] : item, message)}</li>
          ))}
        </ul>
      </MessageBarBody>
    </MessageBar>
  );
}
