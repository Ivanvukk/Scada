import { render } from "@testing-library/react";
import { createMemoryRouter } from "react-router";
import { App } from "./App";
import { routes } from "./routes";

/** Renders the whole application at the given path, which may carry a query, with optional router state. */
export function renderAt(path: string, state?: unknown) {
  const [pathname, query] = path.split("?");
  const search = query === undefined ? "" : `?${query}`;
  const router = createMemoryRouter(routes, { initialEntries: [{ pathname, search, state }] });
  render(<App router={router} />);
  return router;
}
