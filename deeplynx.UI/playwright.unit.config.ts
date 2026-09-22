import { defineConfig } from "@playwright/test";
import { config as loadEnv } from "dotenv";
import path from "path";

// vite.config.ts's loadEnv(mode, cwd, "") inlines NEXT_PUBLIC_* from
// .env.local at build/dev time; this test runner imports source modules
// directly under Node, so it needs the same values in process.env.
loadEnv({ path: path.resolve(__dirname, ".env.local") });

export default defineConfig({
  testDir: "./tests/unit",
  fullyParallel: false,
  workers: 1,
  reporter: "line",
});
