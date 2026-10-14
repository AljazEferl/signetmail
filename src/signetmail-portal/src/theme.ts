import { createDarkTheme, createLightTheme, type BrandVariants, type Theme } from "@fluentui/react-components";

// Znamčna lestvica iz pečatno rdeče (#b02a37 je 80), enaka kot na spletišču.
const brand: BrandVariants = {
  10: "#1d0709",
  20: "#320c10",
  30: "#471116",
  40: "#5c161d",
  50: "#711b23",
  60: "#86202a",
  70: "#9b2530",
  80: "#b02a37",
  90: "#c93241",
  100: "#d04c59",
  110: "#d66873",
  120: "#dc848c",
  130: "#e29ea5",
  140: "#e9b9bd",
  150: "#f1d3d6",
  160: "#f9eced",
};

const fontBase = '"Hanken Grotesk", "Segoe UI", system-ui, -apple-system, sans-serif';

const shape = {
  fontFamilyBase: fontBase,
  borderRadiusMedium: "8px",
  borderRadiusLarge: "12px",
  borderRadiusXLarge: "16px",
} as const;

export const lightTheme: Theme = {
  ...createLightTheme(brand),
  ...shape,
  colorNeutralBackground2: "#f3f5f8",
  colorNeutralBackground3: "#e9edf2",
  colorNeutralForeground1: "#0f1b2b",
  colorNeutralForeground2: "#2c3a4e",
  colorNeutralForeground3: "#53627a",
  colorNeutralStroke2: "#d5dce5",
};

export const darkTheme: Theme = {
  ...createDarkTheme(brand),
  ...shape,
  colorNeutralBackground1: "#0f1a27",
  colorNeutralBackground2: "#0b1520",
  colorNeutralBackground3: "#09111a",
  colorNeutralStroke2: "#243244",
};
