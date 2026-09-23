// server/env.ts
//
// Must be the *first* import in server/index.ts. ES module import
// declarations are all hoisted above a module's own top-level code, so a
// dotenv call written between two `import` lines in index.ts (as this used
// to be) actually runs *after* every one of those imports has already been
// evaluated — including auth.express.ts, whose top-level `authConfig`
// object reads `process.env.NEXTAUTH_SECRET`/`OKTA_*` while the module
// loads. That produced a `MissingSecret` error at Auth.js's first request,
// even though .env.local has the values, because they weren't loaded yet.
// Isolating the dotenv call in its own leaf module with no importers of its
// own, and importing it first, makes it run before any module that reads
// env vars at load time.
import { config } from "dotenv";
import path from "node:path";

config({ path: path.resolve(__dirname, "../.env.local") });
