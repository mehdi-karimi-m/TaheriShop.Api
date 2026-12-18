import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import fs from "node:fs";

// Certificates are optional for mock-only UI tests. Real cookie sessions require HTTPS.
const https =
  process.env.PANEL_TLS_CERT && process.env.PANEL_TLS_KEY
    ? {
        cert: fs.readFileSync(process.env.PANEL_TLS_CERT),
        key: fs.readFileSync(process.env.PANEL_TLS_KEY),
      }
    : undefined;
export default defineConfig({
  base: "/panel/",
  plugins: [react()],
  server: {
    host: "127.0.0.1",
    port: 5173,
    strictPort: true,
    https,
    proxy: {
      "/api": {
        target: process.env.PANEL_API_URL ?? "https://localhost:7163",
        changeOrigin: true,
        secure: process.env.PANEL_ALLOW_SELF_SIGNED !== "true",
      },
    },
  },
  build: {
    outDir: "../../api/TaheriShop.WebApi/wwwroot/panel",
    emptyOutDir: true,
  },
});
