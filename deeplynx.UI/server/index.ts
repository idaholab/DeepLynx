// server/index.ts
//
// Thin Node/Express host for Auth.js, per Phase 6 of the Next-to-Vite
// migration plan. This phase only mounts /api/auth/*; static dist/ serving,
// SPA fallback, and the residual API routes are added in Phases 7/8.
// Next.js loads .env.local by convention; mirror that here since this
// process runs outside Next.
import { config as loadEnv } from "dotenv";
import path from "node:path";
loadEnv({ path: path.resolve(__dirname, "../.env.local") });

import express from "express";
import cookieParser from "cookie-parser";
import { ExpressAuth } from "@auth/express";
import { authConfig } from "./auth.express";
import { authRequestContext } from "./authContext";
import { oauthRouter } from "./routes/oauth";
import { insightRouter } from "./routes/insight";
import { orgLogoRouter } from "./routes/orgLogo";
import { projectLogoRouter } from "./routes/projectLogo";
import { debugRouter } from "./routes/debug";

const app = express();

// Behind a proxy in production (Phase 8); harmless locally.
app.set("trust proxy", true);

app.use(cookieParser());
app.use(express.json());

// Open the AsyncLocalStorage scope so auth.express.ts's jwt/redirect
// callbacks, and any route below that reads getServerSession(req), can read
// the current request's cookies (see authContext.ts).
app.use(["/api/auth", "/api/oauth", "/api/insight", "/api/debug"], (req, res, next) => {
  authRequestContext.run({ req }, next);
});

app.use("/api/auth", ExpressAuth(authConfig));

// Phase 7: residual Next API routes, ported 1:1 onto this host.
app.use("/api", oauthRouter);
app.use("/api", insightRouter);
app.use("/api", orgLogoRouter);
app.use("/api", projectLogoRouter);
if (process.env.NODE_ENV !== "production") {
  app.use("/api", debugRouter);
}

const PORT = Number(process.env.AUTH_SERVER_PORT ?? 3001);
app.listen(PORT, () => {
  console.log(`[auth-server] listening on http://localhost:${PORT}`);
});
