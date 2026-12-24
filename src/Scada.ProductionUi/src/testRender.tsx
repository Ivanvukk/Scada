import { render } from "@testing-library/react";
import { createMemoryRouter } from "react-router";
import { App } from "./App";
import { routes } from "./routes";

/** Renders the whole application at the given path. */
export function renderAt(path: string) {
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  render(<App router={router} />);
  return router;
}
