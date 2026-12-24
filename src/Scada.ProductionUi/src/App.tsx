import { FluentProvider, Toaster } from "@fluentui/react-components";
import { RouterProvider, type DataRouter } from "react-router";
import { theme, toasterId } from "@scada/ui-shared";

/** Application root. */
// SDS-PUI-10 — One FluentProvider with the shared theme, one root Toaster
export function App({ router }: { router: DataRouter }) {
  return (
    <FluentProvider theme={theme}>
      <RouterProvider router={router} />
      <Toaster toasterId={toasterId} />
    </FluentProvider>
  );
}
