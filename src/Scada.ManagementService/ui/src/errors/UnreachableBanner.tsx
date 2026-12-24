import { MessageBar, MessageBarBody } from "@fluentui/react-components";
import { texts } from "../texts";

/** Message that the configuration cannot be reached. */
// SDS-UI-46 — MessageBar shown on an unreachable result
// SDS-VIEW-28 — Optional text replaces the configuration text
export function UnreachableBanner({ show, text }: { show: boolean; text?: string }) {
  if (!show) {
    return null;
  }
  return (
    <MessageBar intent="error">
      <MessageBarBody>{text ?? texts.configurationUnreachable}</MessageBarBody>
    </MessageBar>
  );
}
