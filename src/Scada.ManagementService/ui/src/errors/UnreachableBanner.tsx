import { MessageBar, MessageBarBody } from "@fluentui/react-components";
import { texts } from "../texts";

/** Message that the configuration cannot be reached. */
// SDS-UI-46 — MessageBar shown on an unreachable result
export function UnreachableBanner({ show }: { show: boolean }) {
  if (!show) {
    return null;
  }
  return (
    <MessageBar intent="error">
      <MessageBarBody>{texts.configurationUnreachable}</MessageBarBody>
    </MessageBar>
  );
}
