import type { RouteObject } from "react-router";
import { AppShell } from "./AppShell";
import { JobListPage } from "./jobs/JobListPage";

/** Routes of the production screens. */
export const routes: RouteObject[] = [
  {
    // SDS-PUI-08 — AppShell as layout route around all screens
    element: <AppShell />,
    children: [
      // SDS-PUI-08, SDS-JOB-65 — Jobs view at the root path
      { path: "/", element: <JobListPage /> },
    ],
  },
];
