import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { createBrowserRouter } from "react-router";
import { App } from "./App";
import { routes } from "./routes";
import { texts } from "./texts";

// SDS-UI-04 — Page title from texts.ts
document.title = texts.appTitle;

// SDS-UI-50 — Browser router over the screen routes
const router = createBrowserRouter(routes);

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <App router={router} />
  </StrictMode>,
);
