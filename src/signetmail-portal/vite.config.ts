import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

// Portal se streže iz API-ja pod /portal/ (src/SignetMail.Api/wwwroot/portal).
// Za razvoj z vročim osveževanjem: npm run dev (proxy na API na https://localhost:7180).
const api = process.env.SIGNETMAIL_API_URL ?? "https://localhost:7180";

export default defineConfig({
  base: "/portal/",
  plugins: [react()],
  build: {
    outDir: "../SignetMail.Api/wwwroot/portal",
    emptyOutDir: true,
    chunkSizeWarningLimit: 1500,
  },
  server: {
    port: 5173,
    proxy: {
      "/api": { target: api, secure: false, changeOrigin: true },
      "/portal/config.json": { target: api, secure: false, changeOrigin: true },
      "/assets": { target: api, secure: false, changeOrigin: true },
    },
  },
  test: {
    environment: "jsdom",
    include: ["test/**/*.test.ts?(x)"],
  },
});
