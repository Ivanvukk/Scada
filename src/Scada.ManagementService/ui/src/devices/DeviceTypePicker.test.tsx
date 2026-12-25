import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { deviceTypeNames } from "../api/enums";
import { cssOf } from "@scada/ui-shared/testCss";
import { texts } from "../texts";
import { DeviceTypePicker } from "./DeviceTypePicker";

afterEach(cleanup);

function renderPicker() {
  const onChoose = vi.fn();
  const onCancel = vi.fn();
  render(<DeviceTypePicker open onChoose={onChoose} onCancel={onCancel} />);
  return { onChoose, onCancel, dialog: screen.getByRole("dialog") };
}

describe("DeviceTypePicker", () => {
  it("FDS-UI-03.1, SDS-UI-71 is a Dialog titled Choose a device type with one Card per device type", () => {
    const { dialog } = renderPicker();

    expect(within(dialog).getByText(texts.chooseDeviceType)).toBeTruthy();
    expect(dialog.getAttribute("aria-labelledby")).toBe(within(dialog).getByText(texts.chooseDeviceType).id);
    const cards = dialog.querySelectorAll(".fui-Card");
    expect(cards).toHaveLength(Object.keys(deviceTypeNames).length);
  });

  it("FDS-UI-03.1, SDS-UI-72 lays out the cards in an auto-fill CSS grid", () => {
    const { dialog } = renderPicker();

    const grid = dialog.querySelector(".fui-Card")!.parentElement!;
    expect(cssOf(grid)).toContain("display: grid");
    expect(cssOf(grid)).toMatch(/grid-template-columns: repeat\(auto-fill, minmax\([^)]+\)\)/);
  });

  it("FDS-UI-03.1, SDS-UI-73 each card shows the type name as Subtitle2 and its description", () => {
    const { dialog } = renderPicker();

    const cards = Array.from(dialog.querySelectorAll<HTMLElement>(".fui-Card"));
    expect(cards.map((card) => card.querySelector(".fui-Subtitle2")?.textContent)).toEqual([
      "Simulator",
      "OpcUa",
      "Modbus",
    ]);
    expect(texts.deviceTypeDescriptions).toEqual({
      0: "Simulated values for tests and demos",
      1: "OPC UA server over TCP",
      2: "Modbus TCP device",
    });
    cards.forEach((card, deviceType) => {
      expect(within(card).getByText(texts.deviceTypeDescriptions[deviceType])).toBeTruthy();
    });
  });

  it("FDS-UI-03.1, SDS-UI-74 selecting a card returns its type number", () => {
    const { dialog, onChoose, onCancel } = renderPicker();

    fireEvent.click(within(dialog).getByText("OpcUa"));
    expect(onChoose).toHaveBeenLastCalledWith(1);

    fireEvent.keyDown(within(dialog).getByRole("button", { name: /Modbus/ }), { key: "Enter" });
    expect(onChoose).toHaveBeenLastCalledWith(2);
    expect(onCancel).not.toHaveBeenCalled();
  });

  it("FDS-UI-03.1, SDS-UI-75 Cancel closes without a choice", () => {
    const { dialog, onChoose, onCancel } = renderPicker();

    fireEvent.click(within(dialog).getByRole("button", { name: texts.cancel }));

    expect(onCancel).toHaveBeenCalledOnce();
    expect(onChoose).not.toHaveBeenCalled();
  });
});
