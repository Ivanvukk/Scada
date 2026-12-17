import { createLightTheme, type BrandVariants, type Theme } from "@fluentui/react-components";

// SDS-UI-52 — Neutral gray brand ramp, equal red, green, blue
export const grayBrandRamp: BrandVariants = {
  10: "#0a0a0a",
  20: "#1a1a1a",
  30: "#262626",
  40: "#303030",
  50: "#3b3b3b",
  60: "#454545",
  70: "#505050",
  80: "#5c5c5c",
  90: "#696969",
  100: "#767676",
  110: "#848484",
  120: "#929292",
  130: "#a1a1a1",
  140: "#b0b0b0",
  150: "#c0c0c0",
  160: "#d0d0d0",
};

// SDS-UI-52, SDS-UI-53 — Single theme, color only in Fluent status tokens
export const theme: Theme = createLightTheme(grayBrandRamp);
