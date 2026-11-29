import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  server: { port: 5173, proxy: { "/api": "http://localhost:5080", "/health": "http://localhost:5080" } },
  build: { outDir: "../server/Torqd.Api/wwwroot", emptyOutDir: true },
  test: { environment: "node", include: ["src/**/*.test.ts"] },
});
