import { describe, expect, it } from "vitest";
import { grayBrandRamp, theme } from "./theme";

const hex = /^#([0-9a-f]{2})([0-9a-f]{2})([0-9a-f]{2})(?:[0-9a-f]{2})?$/i;
const rgba = /^rgba?\((\d+),\s*(\d+),\s*(\d+)(?:,\s*[\d.]+)?\)$/i;

/** True when the CSS color has equal red, green, and blue, or is transparent. */
function isGrayOrUncolored(value: string): boolean {
  if (value === "transparent") {
    return true;
  }
  const hexMatch = hex.exec(value);
  const channels = hexMatch
    ? hexMatch.slice(1, 4).map((part) => parseInt(part, 16))
    : rgba.exec(value)?.slice(1, 4).map(Number);
  return channels !== undefined && channels[0] === channels[1] && channels[1] === channels[2];
}

describe("theme", () => {
  it("FDS-UI-01.5, SDS-UI-52 brand ramp is a neutral gray from dark to light", () => {
    const shades = Object.values(grayBrandRamp);
    expect(shades).toHaveLength(16);
    for (const shade of shades) {
      expect(isGrayOrUncolored(shade), shade).toBe(true);
    }
    expect(theme.colorBrandBackground).toBe(grayBrandRamp[80]);
  });

  it("FDS-UI-01.5, SDS-UI-52, SDS-UI-53 uses color only in status tokens", () => {
    const colored = Object.entries(theme)
      .filter(([name, value]) => name.startsWith("color") && typeof value === "string")
      .filter(([name]) => !name.startsWith("colorStatus") && !name.startsWith("colorPalette"))
      .filter(([, value]) => !isGrayOrUncolored(value as string));

    expect(colored).toEqual([]);
    expect(isGrayOrUncolored(theme.colorStatusDangerForeground1)).toBe(false);
  });
});
