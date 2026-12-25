import { useParams, type RouteObject } from "react-router";
import { AppShell } from "./AppShell";
import { JobListPage } from "./jobs/JobListPage";
import { Faceplate } from "./moulding/Faceplate";
import { MouldingView } from "./moulding/MouldingView";
import { TagWatchView } from "./tagWatch/TagWatchView";

/** Faceplate of the device of the path, mounted anew for each device. */
// SDS-MLD-28 — deviceId of the path as the Faceplate key
function FaceplateRoute() {
  const deviceId = useParams().deviceId ?? "";
  return <Faceplate key={deviceId} deviceId={deviceId} />;
}

/** Routes of the production screens. */
export const routes: RouteObject[] = [
  {
    // SDS-PUI-08 — AppShell as layout route around all screens
    element: <AppShell />,
    children: [
      // SDS-PUI-08, SDS-JOB-65 — Jobs view at the root path
      { path: "/", element: <JobListPage /> },
      // SDS-PUI-26 — Tag watch view at /tag-watch
      { path: "/tag-watch", element: <TagWatchView /> },
      // SDS-PUI-27 — Moulding view at /moulding
      { path: "/moulding", element: <MouldingView /> },
      // SDS-MLD-28 — Faceplate at /moulding/:deviceId
      { path: "/moulding/:deviceId", element: <FaceplateRoute /> },
    ],
  },
];
