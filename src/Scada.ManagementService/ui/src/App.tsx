import { FluentProvider, Toaster } from "@fluentui/react-components";
import { RouterProvider, type DataRouter } from "react-router";
import { toasterId } from "./errors/toaster";
import { theme } from "./theme";

/** Application root. */
// SDS-UI-54, SDS-UI-58 — One FluentProvider with theme, one root Toaster
export function App({ router }: { router: DataRouter }) {
  return (
    <FluentProvider theme={theme}>
      <RouterProvider router={router} />
      <Toaster toasterId={toasterId} />
    </FluentProvider>
  );
}
