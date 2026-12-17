import { afterEach, describe, expect, it, vi } from "vitest";
import { request } from "./apiResult";
import { json, stubFetch } from "./fetchDouble";

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("request", () => {
  it("SDS-UI-08 returns ok with the parsed body for a 2xx status", async () => {
    stubFetch(() => json(200, { name: "Press 1" }));

    expect(await request("GET", "/api/devices/x")).toEqual({ kind: "ok", value: { name: "Press 1" } });
  });

  it("SDS-UI-08 returns ok without a value for 204 No Content", async () => {
    stubFetch(() => new Response(null, { status: 204 }));

    expect(await request("DELETE", "/api/devices/x")).toEqual({ kind: "ok", value: undefined });
  });

  it("FDS-UI-02.3, FDS-UI-04.2, FDS-UI-05.4, FDS-UI-06.6, FDS-UI-07.2, SDS-UI-08, SDS-UI-09 maps 404 to notFound", async () => {
    stubFetch(() => json(404, { title: "Not Found", status: 404 }));

    expect(await request("GET", "/api/devices/x")).toEqual({ kind: "notFound" });
  });

  it("FDS-UI-10.1, FDS-UI-10.2, SDS-UI-08, SDS-UI-10 maps 422 to configurationErrors with item names and messages", async () => {
    stubFetch(() =>
      json(422, {
        title: "One or more validation errors occurred.",
        status: 422,
        errors: { Name: ["Name is required."], ReconnectPeriod: ["Too small.", "Must be a number."] },
      }),
    );

    expect(await request("POST", "/api/devices", {})).toEqual({
      kind: "configurationErrors",
      errors: { Name: ["Name is required."], ReconnectPeriod: ["Too small.", "Must be a number."] },
    });
  });

  it("FDS-UI-10.3, SDS-UI-08, SDS-UI-11 maps 400 to invalid", async () => {
    stubFetch(() => json(400, { title: "Bad Request", status: 400 }));

    expect(await request("POST", "/api/devices", {})).toEqual({ kind: "invalid" });
  });

  it("FDS-UI-11.1, SDS-UI-08, SDS-UI-12 maps a rejected fetch to unreachable", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.reject(new TypeError("Failed to fetch"))));

    expect(await request("GET", "/api/devices")).toEqual({ kind: "unreachable" });
  });

  it.each([500, 502, 503, 599])("FDS-UI-11.2, SDS-UI-08, SDS-UI-56 maps status %i to serverError", async (status) => {
    stubFetch(() => json(status, { title: "Error", status }));

    expect(await request("GET", "/api/devices")).toEqual({ kind: "serverError" });
  });

  it.each([401, 403, 405, 409, 415, 429, 302])(
    "FDS-UI-11.3, SDS-UI-08, SDS-UI-56 maps unmapped status %i to serverError",
    async (status) => {
      stubFetch(() => new Response("", { status }));

      expect(await request("GET", "/api/devices")).toEqual({ kind: "serverError" });
    },
  );

  it("FDS-UI-11.3, SDS-UI-56 maps a 2xx response whose body is not JSON to serverError", async () => {
    stubFetch(() => new Response("<html></html>", { status: 200 }));

    expect(await request("GET", "/api/devices")).toEqual({ kind: "serverError" });
  });

  it("SDS-UI-08 sends a body as JSON with its content type", async () => {
    const calls = stubFetch(() => json(201, {}));

    await request("POST", "/api/devices", { name: "Press 1" });

    expect(calls[0]).toMatchObject({ method: "POST", body: { name: "Press 1" }, contentType: "application/json" });
  });
});
