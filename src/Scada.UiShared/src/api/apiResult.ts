// SDS-UI-08 — Result kinds of every API function
export type ApiResult<T> =
  | { kind: "ok"; value: T }
  | { kind: "notFound" }
  | { kind: "configurationErrors"; errors: Record<string, string[]> }
  | { kind: "invalid" }
  | { kind: "unreachable" }
  | { kind: "serverError" };

/** Sends one request to the configuration interface and maps the outcome to an {@link ApiResult}. */
// SDS-UI-08 — Never throws for an HTTP status
export async function request<T>(method: string, url: string, body?: unknown): Promise<ApiResult<T>> {
  const init: RequestInit =
    body === undefined
      ? { method, headers: { Accept: "application/json" } }
      : {
          method,
          headers: { Accept: "application/json", "Content-Type": "application/json" },
          body: JSON.stringify(body),
        };

  let response: Response;
  try {
    response = await fetch(url, init);
  } catch {
    // SDS-UI-12 — Rejected fetch means no response
    return { kind: "unreachable" };
  }

  if (response.ok) {
    const value = await readJson(response);
    // SDS-UI-56 — 2xx body that is not JSON is an unmapped response
    return value.read ? { kind: "ok", value: value.json as T } : { kind: "serverError" };
  }
  switch (response.status) {
    // SDS-UI-09 — 404 maps to notFound
    case 404:
      return { kind: "notFound" };
    // SDS-UI-10 — 422 maps to configurationErrors from ValidationProblemDetails
    case 422:
      return { kind: "configurationErrors", errors: readErrors(await readJson(response)) };
    // SDS-UI-11 — 400 maps to invalid
    case 400:
      return { kind: "invalid" };
    // SDS-UI-56 — 5xx and every other status map to serverError
    default:
      return { kind: "serverError" };
  }
}

type JsonRead = { read: true; json: unknown } | { read: false };

/** Reads the body as JSON. An empty body reads as undefined, an unreadable body as not read. */
async function readJson(response: Response): Promise<JsonRead> {
  try {
    const text = await response.text();
    return { read: true, json: text === "" ? undefined : (JSON.parse(text) as unknown) };
  } catch {
    return { read: false };
  }
}

/** Takes the item names and messages from the errors member of a ValidationProblemDetails body. */
// SDS-UI-10 — Item names with messages from the errors member
function readErrors(body: JsonRead): Record<string, string[]> {
  const errors: Record<string, string[]> = {};
  if (!body.read || typeof body.json !== "object" || body.json === null) {
    return errors;
  }
  const member = (body.json as { errors?: unknown }).errors;
  if (typeof member !== "object" || member === null) {
    return errors;
  }
  for (const [item, messages] of Object.entries(member)) {
    if (Array.isArray(messages)) {
      errors[item] = messages.filter((message): message is string => typeof message === "string");
    }
  }
  return errors;
}
