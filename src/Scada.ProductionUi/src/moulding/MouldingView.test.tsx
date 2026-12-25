import { act, cleanup, fireEvent, screen } from "@testing-library/react";
import { json, stubFetch, type FetchCall } from "@scada/ui-shared/fetchDouble";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { E77DeviceDto } from "../api/mouldingApi";
import { tagServiceUrl } from "../api/testData";
import { renderAt } from "../testRender";
import { texts } from "../texts";

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const press1: E77DeviceDto = { id: "0193a2b4-0000-7000-8000-000000000071", name: "Moulding 1" };
const press2: E77DeviceDto = { id: "0193a2b4-0000-7000-8000-000000000072", name: "Moulding 2" };
const devicesUrl = `${tagServiceUrl}/api/devices`;

/** TagService double: devices by handler, faceplates of both devices without Machine description. */
function stubTagService(onDevices: () => Response | Promise<Response> = () => json(200, [press1, press2])): FetchCall[] {
  return stubFetch((call) => {
    if (call.url === devicesUrl) {
      return onDevices();
    }
    if (call.url === `${tagServiceUrl}/api/tags`) {
      return json(200, []);
    }
    if (call.url.endsWith("/machine-description")) {
      return json(404, {});
    }
    return new Response(`no test response for ${call.method} ${call.url}`, { status: 599 });
  });
}

describe("MouldingView", () => {
  it("FDS-MLD-01.1, SDS-MLD-24, SDS-MLD-26, SDS-MLD-52 lists the E77 devices by name", async () => {
    const calls = stubTagService();

    renderAt("/moulding");

    await screen.findByRole("link", { name: press1.name });
    expect(screen.getAllByRole("link").map((link) => link.textContent)).toEqual([press1.name, press2.name]);
    expect(calls.map((call) => `${call.method} ${call.url}`)).toEqual([`GET ${devicesUrl}`]);
  });

  it("FDS-MLD-01.2, FDS-MLD-01.3, SDS-MLD-27, SDS-MLD-28, SDS-MLD-52 opens the faceplate of each chosen device on a page of its own", async () => {
    stubTagService();
    const router = renderAt("/moulding");

    fireEvent.click(await screen.findByRole("link", { name: press2.name }));

    expect(await screen.findByRole("heading", { level: 1, name: press2.name })).toBeTruthy();
    expect(router.state.location.pathname).toBe(`/moulding/${press2.id}`);

    await act(() => router.navigate("/moulding"));
    fireEvent.click(await screen.findByRole("link", { name: press1.name }));

    expect(await screen.findByRole("heading", { level: 1, name: press1.name })).toBeTruthy();
    expect(router.state.location.pathname).toBe(`/moulding/${press1.id}`);
  });

  it("FDS-MLD-09.1, SDS-MLD-45, SDS-MLD-52 shows the unreachable message", async () => {
    stubTagService(() => Promise.reject(new TypeError("Failed to fetch")));

    renderAt("/moulding");

    await screen.findByText(texts.tagServiceUnreachable);
    expect(screen.queryByRole("link", { name: press1.name })).toBeNull();
  });

  it("FDS-MLD-09.2, SDS-MLD-45, SDS-MLD-52 shows the request failed message", async () => {
    stubTagService(() => json(500, {}));

    renderAt("/moulding");

    await screen.findByText(texts.requestFailed);
    expect(screen.queryByRole("link", { name: press1.name })).toBeNull();
  });
});
