// server/index.ts
//
// Thin Node/Express host for Auth.js (Phase 6) and the residual Next API
// routes (Phase 7). Phase 8 adds static dist/ serving and SPA deep-link
// fallback, so this process is self-sufficient in production and no longer
// depends on Vite's dev proxy.
// Next.js loads .env.local by convention; mirror that here since this
// process runs outside Next. Must stay the first import — see env.ts.
import "./env";

import path from "node:path";
import { existsSync } from "node:fs";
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

// @auth/express's toWebRequest() builds its view of the request from
// req.protocol + req.get("host"), which only reports "https" when an
// upstream proxy actually forwards X-Forwarded-Proto correctly. Next.js/
// next-auth avoided this by trusting the explicit NEXTAUTH_URL env var for
// callback/redirect URL construction instead of sniffing the request; do the
// same here so a proxy chain that terminates TLS without forwarding the
// original scheme (as INL's dev ingress does) can't make Auth.js think every
// request is plain http.
const nextAuthUrlScheme = (() => {
  try {
    return new URL(process.env.NEXTAUTH_URL ?? "").protocol.replace(":", "");
  } catch {
    return undefined;
  }
})();
if (nextAuthUrlScheme) {
  app.use((req, _res, next) => {
    req.headers["x-forwarded-proto"] = nextAuthUrlScheme;
    next();
  });
}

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

// Phase 8: serve the built Vite SPA and fall back to index.html for deep
// links. __dirname is dist-server/ in the esbuild-bundled production file
// (../dist is the copied SPA next to it); under tsx in dev it's server/
// (../dist is the repo's dist/, unused since Vite dev serves pages on 3000).
// Guarded by existsSync so dev:auth works without a prior `vite build`.
const distDir = process.env.UI_STATIC_DIR ?? path.resolve(__dirname, "../dist");
if (existsSync(distDir)) {
  app.use(express.static(distDir, { index: false }));

  // Express 5 / path-to-regexp v8 rejects a bare "*" route string, so the
  // SPA fallback is a path-less middleware instead of app.get("*", ...).
  app.use((req, res, next) => {
    if (req.method !== "GET" && req.method !== "HEAD") return next();
    if (req.path.startsWith("/api")) return next();
    res.sendFile(path.join(distDir, "index.html"));
  });
}

const PORT = Number(process.env.PORT ?? process.env.AUTH_SERVER_PORT ?? 3001);
app.listen(PORT, () => {
  console.log(`[auth-server] listening on http://localhost:${PORT}`);
});
