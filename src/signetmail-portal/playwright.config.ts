import { defineConfig } from "@playwright/test";

// Test od konca do konca proti PRAVEMU API-ju v okolju Development (vzorčni uporabniki, razvojna prijava).
// CI: API teče na http://localhost:5180 in streže zgrajen portal pod /portal/.
export default defineConfig({
  testDir: "e2e",
  timeout: 60_000,
  expect: { timeout: 10_000 },
  retries: 0,
  reporter: [["list"]],
  use: {
    baseURL: process.env.PORTAL_URL ?? "http://localhost:5180",
    viewport: { width: 1440, height: 900 },
    screenshot: "only-on-failure",
    trace: "retain-on-failure",
  },
});
