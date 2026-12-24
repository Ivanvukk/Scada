import { FluentProvider, Input } from "@fluentui/react-components";
import { cleanup, render, screen } from "@testing-library/react";
import type { ReactNode } from "react";
import { afterEach, describe, expect, it } from "vitest";
import { theme } from "../theme";
import { ErrorSummary } from "./ErrorSummary";
import { FieldError } from "./FieldError";
import { UnreachableBanner } from "./UnreachableBanner";

afterEach(cleanup);

const renderInProvider = (node: ReactNode) => render(<FluentProvider theme={theme}>{node}</FluentProvider>);

const labels = { name: "Name", settings: "Settings", reconnectPeriod: "Reconnect period (ms)", deviceId: "Device" };
const format = (label: string, message: string) => `${label}: ${message}`;
const unreachableText = "The service cannot be reached.";

describe("error components", () => {
  it("FDS-UI-10.1, SDS-UI-41, SDS-PUI-16 ErrorSummary lists every message in an error MessageBar", () => {
    const { container } = renderInProvider(<ErrorSummary errors={{ name: ["A.", "B."], settings: ["C."] }} labels={labels} format={format} />);

    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Name: A.",
      "Name: B.",
      "Settings: C.",
    ]);
    expect(container.querySelector(".fui-MessageBar")).not.toBeNull();
  });

  it("FDS-UI-10.7, SDS-UI-138 ErrorSummary names each error by its field label, and by the item name without a label", () => {
    renderInProvider(
      <ErrorSummary
        errors={{ reconnectPeriod: ["A."], deviceId: ["D."], unknownItem: ["E."] }}
        labels={labels}
        format={format}
      />,
    );

    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Reconnect period (ms): A.",
      "Device: D.",
      "unknownItem: E.",
    ]);
  });

  it("FDS-UI-10.6, SDS-UI-41 ErrorSummary shows nothing without a configurationErrors result", () => {
    const { container } = renderInProvider(<ErrorSummary errors={undefined} labels={labels} format={format} />);

    expect(container.querySelector(".fui-MessageBar")).toBeNull();
  });

  it("FDS-UI-10.2, SDS-UI-42 FieldError shows only the messages of its own item name", () => {
    const errors = { name: ["Taken."], settings: ["Required."] };
    renderInProvider(
      <>
        <FieldError name="name" label="Name" errors={errors}>
          <Input />
        </FieldError>
        <FieldError name="description" label="Description" errors={errors}>
          <Input />
        </FieldError>
      </>,
    );

    expect(screen.getByText("Taken.")).toBeTruthy();
    expect(screen.queryByText("Required.")).toBeNull();
    expect(screen.getByLabelText("Name").getAttribute("aria-invalid")).toBe("true");
    expect(screen.getByLabelText("Description").getAttribute("aria-invalid")).not.toBe("true");
  });

  it("FDS-UI-11.1, SDS-UI-46, SDS-PUI-16 UnreachableBanner shows the given text only when asked", () => {
    const { rerender } = renderInProvider(<UnreachableBanner show={false} text={unreachableText} />);
    expect(screen.queryByText(unreachableText)).toBeNull();

    rerender(
      <FluentProvider theme={theme}>
        <UnreachableBanner show text={unreachableText} />
      </FluentProvider>,
    );
    expect(screen.getByText(unreachableText)).toBeTruthy();
  });
});
