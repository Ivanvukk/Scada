import { Navigate, type RouteObject } from "react-router";
import { AppShell } from "./AppShell";
import { DeviceDetailPage } from "./devices/DeviceDetailPage";
import { DeviceForm } from "./devices/DeviceForm";
import { DeviceListPage } from "./devices/DeviceListPage";
import { Placeholder } from "./Placeholder";
import { texts } from "./texts";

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
      { path: "/tags", element: <Placeholder title={texts.tagList} /> },
      { path: "/tags/new", element: <Placeholder title={texts.tagNew} /> },
      { path: "/tags/:tagId", element: <Placeholder title={texts.tagDetails} /> },
      { path: "/tags/:tagId/edit", element: <Placeholder title={texts.tagEdit} /> },
    ],
  },
];
