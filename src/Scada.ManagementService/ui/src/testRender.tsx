import { render } from "@testing-library/react";
import { createMemoryRouter } from "react-router";
import { App } from "./App";
import { routes } from "./routes";

/** Renders the whole application at the given path, with optional router state. */
export function renderAt(path: string, state?: unknown) {
  const router = createMemoryRouter(routes, { initialEntries: [{ pathname: path, state }] });
  render(<App router={router} />);
  return router;
}
