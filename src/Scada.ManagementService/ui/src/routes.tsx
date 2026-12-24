import { Navigate, type RouteObject } from "react-router";
import { AppShell } from "./AppShell";
import { DeviceDetailPage } from "./devices/DeviceDetailPage";
import { DeviceForm } from "./devices/DeviceForm";
import { DeviceListPage } from "./devices/DeviceListPage";
import { JobListPage } from "./jobs/JobListPage";
import { TagDetailPage } from "./tags/TagDetailPage";
import { TagForm } from "./tags/TagForm";
import { TagListPage } from "./tags/TagListPage";

// SDS-UI-50 — Routes of the device and tag screens
export const routes: RouteObject[] = [
  {
    // SDS-UI-59 — AppShell as layout route around all screens
    element: <AppShell />,
    children: [
      // SDS-UI-65 — Root address redirects to the device list
      { path: "/", element: <Navigate to="/devices" replace /> },
      // SDS-UI-14 — Device list route
      { path: "/devices", element: <DeviceListPage /> },
      // SDS-UI-19 — New device form route
      { path: "/devices/new", element: <DeviceForm /> },
      // SDS-UI-18 — Device detail route
      { path: "/devices/:deviceId", element: <DeviceDetailPage /> },
      // SDS-UI-21 — Edit device form route
      { path: "/devices/:deviceId/edit", element: <DeviceForm /> },
      // SDS-UI-26 — Tag list route
      { path: "/tags", element: <TagListPage /> },
      // SDS-UI-133 — New tag form route
      { path: "/tags/new", element: <TagForm /> },
      // SDS-UI-32 — Tag detail route
      { path: "/tags/:tagId", element: <TagDetailPage /> },
      // SDS-UI-35 — Edit tag form route
      { path: "/tags/:tagId/edit", element: <TagForm /> },
      // SDS-JOB-65 — Jobs list route
      { path: "/jobs", element: <JobListPage /> },
    ],
  },
];
