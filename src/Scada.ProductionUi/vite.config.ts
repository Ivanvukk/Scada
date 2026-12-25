import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

// SDS-PUI-01 — Vite with the React plugin, build output to dist
export default defineConfig({
  plugins: [react()],
  build: {
    outDir: "dist",
    emptyOutDir: true,
  },
  // SDS-PUI-24 — Dev server on port 5174
  server: {
    port: 5174,
  },
  test: {
    environment: "jsdom",
    // SDS-PUI-17 — Shared test setup, then the test JobService address
    setupFiles: ["@scada/ui-shared/testSetup", "src/testConfig.ts"],
  },
});
