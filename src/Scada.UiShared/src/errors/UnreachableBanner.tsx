import { MessageBar, MessageBarBody } from "@fluentui/react-components";

/** Message that a service cannot be reached. */
// SDS-UI-46, SDS-PUI-16 — MessageBar with the given text on an unreachable result
export function UnreachableBanner({ show, text }: { show: boolean; text: string }) {
  if (!show) {
    return null;
  }
  return (
    <MessageBar intent="error">
      <MessageBarBody>{text}</MessageBarBody>
    </MessageBar>
  );
}
