import { defineConfig } from "vitest/config";

// SDS-PUI-13, SDS-PUI-17 — Tests of the shared source in jsdom
export default defineConfig({
  test: {
    environment: "jsdom",
    setupFiles: ["src/testSetup.ts"],
  },
});
