import { MessageBar, MessageBarBody } from "@fluentui/react-components";
import { texts } from "../texts";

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
            <li key={index}>{texts.configurationError(item, message)}</li>
          ))}
        </ul>
      </MessageBarBody>
    </MessageBar>
  );
}
