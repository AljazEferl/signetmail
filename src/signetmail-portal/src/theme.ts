import { createDarkTheme, createLightTheme, type BrandVariants, type Theme } from "@fluentui/react-components";

// Barve so enake kot na spletišču (signetmail.si): papir, tinta (temno zelena), modra za povezave,
// rumen marker in rdeč pečat. Glavni gumbi so v tinti, povezave modre, rdeča je samo za znak in izbiro.
// Lestvica tinte: 80 je glavna barva gumbov v svetlem načinu.
const ink: BrandVariants = {
  10: "#050807",
  20: "#0b100e",
  30: "#111815",
  40: "#151e1a",
  50: "#18221e",
  60: "#1b2621",
  70: "#1e2b25",
  80: "#1a231f",
  90: "#33423b",
  100: "#4a5a52",
  110: "#64736b",
  120: "#808d86",
  130: "#9ca7a1",
  140: "#bac2bd",
  150: "#d8ddd9",
  160: "#eef1ee",
};

const fontBase = '"Familjen Grotesk", "Segoe UI", system-ui, -apple-system, sans-serif';

const shape = {
  fontFamilyBase: fontBase,
  borderRadiusSmall: "2px",
  borderRadiusMedium: "3px",
  borderRadiusLarge: "4px",
  borderRadiusXLarge: "6px",
} as const;

export const lightTheme: Theme = {
  ...createLightTheme(ink),
  ...shape,
  colorNeutralBackground1: "#fbfcfa",
  colorNeutralBackground1Hover: "#f2f4f0",
  colorNeutralBackground1Pressed: "#e8ebe6",
  colorNeutralBackground2: "#f4f5f1",
  colorNeutralBackground3: "#eef0eb",
  colorNeutralBackground4: "#e7eae4",
  colorSubtleBackgroundHover: "#e9ece6",
  colorSubtleBackgroundPressed: "#dfe3dc",
  colorNeutralForeground1: "#1a231f",
  colorNeutralForeground2: "#33403a",
  colorNeutralForeground3: "#56625b",
  colorNeutralForeground4: "#6f7a73",
  colorNeutralStroke1: "#b8c0b8",
  colorNeutralStroke2: "#d3d9d1",
  colorNeutralStroke3: "#e3e7e1",
  colorBrandForegroundLink: "#2546c8",
  colorBrandForegroundLinkHover: "#1b3599",
  colorBrandForegroundLinkPressed: "#152a7a",
  colorStrokeFocus2: "#2546c8",
};

export const darkTheme: Theme = {
  ...createDarkTheme(ink),
  ...shape,
  colorNeutralBackground1: "#19211d",
  colorNeutralBackground1Hover: "#1f2924",
  colorNeutralBackground1Pressed: "#24302a",
  colorNeutralBackground2: "#141b18",
  colorNeutralBackground3: "#121815",
  colorNeutralBackground4: "#0f1412",
  colorNeutralForeground1: "#e6ebe4",
  colorNeutralForeground2: "#c9d0c8",
  colorNeutralForeground3: "#a2aca5",
  colorNeutralStroke1: "#46524b",
  colorNeutralStroke2: "#2e3833",
  colorNeutralStroke3: "#252e2a",
  // V temnem načinu je glavni gumb svetel s temnim besedilom (kot na spletišču).
  colorBrandBackground: "#e6ebe4",
  colorBrandBackgroundHover: "#ffffff",
  colorBrandBackgroundPressed: "#cfd6cd",
  colorBrandBackgroundSelected: "#e6ebe4",
  colorNeutralForegroundOnBrand: "#121815",
  colorBrandForeground1: "#e6ebe4",
  colorBrandForeground2: "#c9d0c8",
  colorBrandStroke1: "#e6ebe4",
  colorCompoundBrandBackground: "#e6ebe4",
  colorCompoundBrandBackgroundHover: "#ffffff",
  colorCompoundBrandStroke: "#e6ebe4",
  colorCompoundBrandForeground1: "#e6ebe4",
  colorBrandForegroundLink: "#93a9ff",
  colorBrandForegroundLinkHover: "#b3c2ff",
  colorBrandForegroundLinkPressed: "#7d95f0",
  colorStrokeFocus2: "#93a9ff",
};
