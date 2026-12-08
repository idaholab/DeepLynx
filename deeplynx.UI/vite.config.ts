import { defineConfig, loadEnv } from "vite";
import react from "@vitejs/plugin-react";
import path from "path";

export default defineConfig(({ mode }) => {
  // Next inlines `process.env.NEXT_PUBLIC_*` at build time; every unmodified
  // "use client" file (api.ts, AuthGuard, RBACContext, useSafeSession, ...)
  // still reads it that way. Vite doesn't polyfill `process` in the browser,
  // so mirror Next's behavior with static replacements instead of rewriting
  // every call site. loadEnv's third arg ("") lifts the NEXT_PUBLIC_ prefix
  // restriction Vite's default env loading would otherwise apply.
  const env = loadEnv(mode, process.cwd(), "");
  const define: Record<string, string> = {};
  for (const key of Object.keys(env)) {
    if (key.startsWith("NEXT_PUBLIC_")) {
      define[`process.env.${key}`] = JSON.stringify(env[key]);
    }
  }

  return {
    plugins: [react()],
    define,
    server: {
      // The thin Node/Express host (server/index.ts) runs separately in dev
      // (npm run dev:auth) — proxy all /api/* calls to it so next-auth/react's
      // client calls (session/csrf/signin/callback) and the Phase 7 residual
      // routes (insight/logo/oauth/debug) resolve under `vite dev` the same
      // way they do under Next. Safe to broaden beyond /api/auth: backend
      // calls go through the absolute NEXT_PUBLIC_API_URL baseURL, not a
      // relative /api path, so there's no collision.
      proxy: {
        "/api": {
          target: `http://localhost:${env.AUTH_SERVER_PORT ?? "3001"}`,
          // changeOrigin rewrites the outgoing Host header to match the
          // target (localhost:3001). @auth/express derives its callback/
          // redirect_uri from that same Host header (toWebRequest ->
          // req.get("host")), so with changeOrigin on it computes
          // http://localhost:3001/api/auth/callback/okta for the token
          // exchange while the /authorize step used the explicit
          // REDIRECT_LINK (http://localhost:3000/...) — Okta then rejects
          // the mismatch as invalid_grant. Leaving Host untouched keeps both
          // steps on the browser-visible port.
          changeOrigin: false,
        },
      },
    },
    resolve: {
      alias: {
        "@": path.resolve(__dirname, "./src"),
        "next/navigation": path.resolve(__dirname, "./src/compat/next-navigation.tsx"),
        "next/link": path.resolve(__dirname, "./src/compat/next-link.tsx"),
        "next/image": path.resolve(__dirname, "./src/compat/next-image.tsx"),
      },
    },
  };
});
