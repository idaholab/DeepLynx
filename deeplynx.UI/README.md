# deeplynx.UI

A Vite + React Router single-page app, served in production by a thin Node/Express host. This app was migrated off Next.js App Router; this document describes the resulting architecture.

## Architecture

- **Browser app** (`src/`): a Vite-built SPA. Entry is `src/main.tsx` → `src/core/router/routes.tsx` (`createBrowserRouter`). Routes render through per-feature `src/features/<feature>/**/<Name>Route.tsx` modules, which replace Next's server-component data fetching with React Router loaders.
- **Thin Node/Express host** (`server/index.ts`): the only server this app runs. In production it serves the built `dist/` assets, falls back to `dist/index.html` for any unmatched `GET`/`HEAD` route (client-side routing), and hosts:
  - `/api/auth/*` — Auth.js via `@auth/express` (`server/auth.express.ts`), the Okta OIDC flow, session/JWT handling.
  - A handful of residual routes (`server/routes/*`) that must run on the server: Insight proxying, organization/project logo storage, OAuth device-flow authorize, and a dev-only debug router (disabled when `NODE_ENV=production`).
- Source layout (feature-based):
  - `src/core/` — app infrastructure: `router/` (routes, layouts, auth guard), `providers/` (React contexts), `auth/` and `api/` (the two seams below).
  - `src/features/<feature>/` — everything one feature needs (pages, components, hooks, feature-only API clients and types). A feature may import from `shared/` and `core/`, never from another feature (enforced by ESLint `import/no-restricted-paths`).
  - `src/shared/` — code used by two or more features (`components/`, `hooks/`, `api/`, `types/`, `lib/`, `themes/`). Move code here only once a second feature needs it.
- Compat shims (`src/compat/next-navigation.tsx`, `next-link.tsx`, `next-image.tsx`), aliased in `vite.config.ts`'s `resolve.alias` (and mirrored in `tsconfig.json`'s `paths`), let a large set of unmigrated component files keep their original `next/navigation`/`next/link`/`next/image` imports without depending on the `next` package.

## The two seams

Any change touching session/auth or backend API calls should go through one of these — never add a new direct dependency on an auth library or a new ad-hoc `fetch`/`axios` call site outside them:

- **Auth seam**: `useSafeSession` (`src/core/auth/useSafeSession.ts`) + the Axios interceptor in `src/core/api/api.ts`. Both currently sit on `next-auth/react`'s client hooks (`useSession`, `signIn`, `signOut`), talking to `/api/auth/*` on the Express host.
- **API seam**: `src/core/api/api.ts`, a config-driven Axios instance. Browser-visible request paths are preserved from the Next-era app.

Keeping all call sites behind these two seams is what makes a later architecture change (e.g. moving the Insight/logo/OAuth handlers into `deeplynx.api`, or swapping Auth.js for `@okta/okta-react`) a change to the seam only, not a rewrite of dozens of components.

## Development

```bash
npm run dev        # Vite (3000) + the Express host (3001) together, with /api proxied to it
npm run lint        # ESLint (flat config)
npm run test:unit   # Playwright unit tests (tests/unit)
npm run test:e2e    # Playwright e2e tests
```

`npm run dev:vite` / `npm run dev:auth` run either half alone if needed.

## Production build

```bash
npm run build       # = build:all: vite build (dist/) + esbuild-bundles server/index.ts (dist-server/index.js)
npm run start        # = start:server: node dist-server/index.js
```

This is exactly what both `Dockerfiles/ui/Dockerfile.local` and `Dockerfiles/ui/Dockerfile.public` do: build with `npm run build:all`, ship only `dist/` + `dist-server/` into the final image, and run `node dist-server/index.js`.

Client-visible config (`NEXT_PUBLIC_API_URL`, `NEXT_PUBLIC_API_VERSION`, `NEXT_PUBLIC_DOCS_PATH`, `NEXT_PUBLIC_DISABLE_FRONTEND_AUTHENTICATION`, `NEXT_PUBLIC_VISUALIZE_URL`) is inlined at build time by `vite.config.ts`'s `define` (mirroring how Next inlined `NEXT_PUBLIC_*`) — it is baked into the built JS, not read at runtime. Server secrets (`OKTA_CLIENT_SECRET`, `NEXTAUTH_SECRET`, `SERVICE_TOKEN`, `BACKEND_*`, `LOGO_STORAGE_DIRECTORY`) are read only by `server/` at runtime and must never appear in `dist/assets/*.js`.

## A note on `next`

This package no longer depends on `next`. It can still show up in `node_modules` because `next-auth@5`'s client hooks (kept for the auth seam) declare `next` as a required peer dependency — npm installs it to satisfy that peer, but nothing in this codebase imports or executes it, and the Docker production image never copies `node_modules` into the final stage.

## Rollback

The Next.js → Vite cutover landed as one commit that deletes ~62 Next-only files (App Router `page.tsx`/`layout.tsx`/`loading.tsx`, `src/app/api/**/route.ts`, `src/proxy.ts`, root `auth.ts`, `next.config.ts`, `next-env.d.ts`, `src/app/lib/server_service/**`) and rewrites `package.json` scripts, `eslint.config.mjs`, and `tsconfig.json`. `git revert <that commit>` restores all of it; a full runtime revert additionally requires reverting the Dockerfiles' `CMD`/build step and reinstalling `next` + `eslint-config-next` via `npm install`.
