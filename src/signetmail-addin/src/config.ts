import type { AddinConfig } from "./shared/signature";

// Vrednosti vstavi esbuild ob buildu (scripts/build.mjs), glej SIGNETMAIL_API_URL in SIGNETMAIL_DEV_AUTH.
declare const __SIGNETMAIL_API_URL__: string;
declare const __SIGNETMAIL_DEV_AUTH__: boolean;

export const config: AddinConfig = {
  apiBaseUrl: __SIGNETMAIL_API_URL__,
  devAuth: __SIGNETMAIL_DEV_AUTH__,
};
