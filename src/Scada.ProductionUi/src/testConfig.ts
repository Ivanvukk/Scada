import { json } from "@scada/ui-shared/fetchDouble";
import { vi } from "vitest";
import { jobServiceUrl } from "./api/testData";
import { loadConfig } from "./config";

// Every test file reads the test JobService address once, as main.tsx does before rendering.
vi.stubGlobal("fetch", async () => json(200, { jobServiceUrl }));
await loadConfig();
vi.unstubAllGlobals();
