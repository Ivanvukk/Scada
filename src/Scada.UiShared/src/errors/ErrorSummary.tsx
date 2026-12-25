import { MessageBar, MessageBarBody } from "@fluentui/react-components";

/** Props of {@link ErrorSummary}. */
export interface ErrorSummaryProps {
  errors: Record<string, string[]> | undefined;
  /** Form field labels by item name. */
  labels: Readonly<Record<string, string>>;
  /** Text of one error from its label and message. */
  format: (label: string, message: string) => string;
}

/** Lists every message of a configurationErrors result above a form. */
// SDS-UI-41, SDS-PUI-16 — Every reported message in an error MessageBar
export function ErrorSummary({ errors, labels, format }: ErrorSummaryProps) {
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
            <li key={index}>{format(Object.hasOwn(labels, item) ? labels[item] : item, message)}</li>
          ))}
        </ul>
      </MessageBarBody>
    </MessageBar>
  );
}
