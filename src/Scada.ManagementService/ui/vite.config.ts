import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

// SDS-UI-49 — Vite with the React plugin
export default defineConfig({
  plugins: [react()],
  // SDS-UI-03 — Default build target, no polyfills
  build: {
    // SDS-UI-47 — Build output goes to the service's wwwroot
    outDir: "../wwwroot",
    emptyOutDir: true,
  },
  test: {
    environment: "jsdom",
    // SDS-PUI-17 — Shared test setup
    setupFiles: ["@scada/ui-shared/testSetup"],
  },
});
