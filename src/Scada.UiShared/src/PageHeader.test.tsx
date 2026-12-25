import { Button } from "@fluentui/react-components";
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { PageHeader, PageStack } from "./PageHeader";
import { cssOf } from "./testCss";

afterEach(cleanup);

describe("PageHeader", () => {
  it("FDS-UI-01.5, SDS-UI-66 renders the title as Title2 in an h1 on the left and the actions on the right of one row", () => {
    render(<PageHeader title="Some page" actions={<Button>Act</Button>} />);

    const heading = screen.getByRole("heading", { level: 1, name: "Some page" });
    expect(heading.classList.contains("fui-Title2")).toBe(true);
    const row = heading.parentElement!;
    const button = screen.getByRole("button", { name: "Act" });
    expect(row.contains(button)).toBe(true);
    expect(row.firstElementChild).toBe(heading);
    expect(row.lastElementChild?.contains(button)).toBe(true);
    const css = cssOf(row);
    expect(css).toContain("display: flex");
    expect(css).toContain("justify-content: space-between");
    expect(css).toContain("align-items: center");
  });

  it("FDS-UI-01.5, SDS-UI-67 stacks the parts of a page in one column with a spacingVerticalL gap", () => {
    render(
      <PageStack>
        <PageHeader title="Some page" />
        <p>content</p>
      </PageStack>,
    );

    const stack = screen.getByText("content").parentElement!;
    expect(stack.contains(screen.getByRole("heading", { level: 1 }))).toBe(true);
    const css = cssOf(stack);
    expect(css).toContain("flex-direction: column");
    expect(css).toContain("gap: var(--spacingVerticalL)");
  });
});
