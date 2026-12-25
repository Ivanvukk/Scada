import { vi } from "vitest";

/** One recorded call to the fetch test double. */
export interface FetchCall {
  url: string;
  method: string;
  body: unknown;
  contentType: string | null;
}

/** Replaces the global fetch with a double that returns the given response and records each call. */
// SDS-PUI-17 — Shared fetch test double
export function stubFetch(respond: (call: FetchCall) => Response | Promise<Response>): FetchCall[] {
  const calls: FetchCall[] = [];
  vi.stubGlobal(
    "fetch",
    vi.fn(async (url: string, init?: RequestInit) => {
      const call: FetchCall = {
        url,
        method: init?.method ?? "GET",
        body: typeof init?.body === "string" ? (JSON.parse(init.body) as unknown) : undefined,
        contentType: new Headers(init?.headers).get("Content-Type"),
      };
      calls.push(call);
      return respond(call);
    }),
  );
  return calls;
}

/** A JSON response with the given status. */
export const json = (status: number, body: unknown): Response =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

/** Responses by "METHOD url". A call that the table does not name fails the test with a 599 response. */
export function stubRoutes(table: Record<string, (call: FetchCall) => Response>): FetchCall[] {
  return stubFetch((call) => {
    const respond = table[`${call.method} ${call.url}`];
    return respond ? respond(call) : new Response(`no test response for ${call.method} ${call.url}`, { status: 599 });
  });
}
