import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { createBrowserRouter } from "react-router";
import { App } from "./App";
import { loadConfig } from "./config";
import { routes } from "./routes";
import { texts } from "./texts";

// SDS-PUI-04, SDS-TWT-20 — Service addresses read before the first render
await loadConfig();

// SDS-PUI-09 — Page title from texts.ts
document.title = texts.appTitle;

// SDS-PUI-08 — Browser router over the screen routes
const router = createBrowserRouter(routes);

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <App router={router} />
  </StrictMode>,
);
