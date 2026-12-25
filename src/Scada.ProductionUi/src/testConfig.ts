import { json } from "@scada/ui-shared/fetchDouble";
import { vi } from "vitest";
import { jobServiceUrl, tagServiceUrl } from "./api/testData";
import { loadConfig } from "./config";

// Every test file reads the test service addresses once, as main.tsx does before rendering.
vi.stubGlobal("fetch", async () => json(200, { jobServiceUrl, tagServiceUrl }));
await loadConfig();
vi.unstubAllGlobals();
