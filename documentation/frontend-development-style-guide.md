# DeepLynx Nexus Frontend Development Style Guide

This guide documents frontend development conventions for DeepLynx Nexus. It is written in Markdown so it can be used in GitHub or copied into Confluence.

This guide intentionally excludes backend API, business logic, data access, and .NET conventions.

## Purpose

Use this guide when adding or changing pages, route layouts, client components, frontend services, shared UI components, theme behavior, frontend tests, or user-facing interactions in `deeplynx.UI`.

The goal is consistency:

- Keep routes thin and workflow-specific.
- Keep reusable UI in shared components.
- Keep API calls in service modules.
- Use the established theme tokens.
- Preserve the adapter (loader/route) and client-component boundary.
- Make user flows easy to test with Playwright.

## Frontend App Breakdown

The primary frontend lives in `deeplynx.UI` and uses Vite, React Router, React, TypeScript, Tailwind CSS, DaisyUI, and Playwright. A thin Express host (`server/`) serves Auth.js (`@auth/express`) and a small set of residual backend-facing routes; it also serves the built SPA (`dist/`) with deep-link fallback in production. See [AGENTS.md](../deeplynx.UI/AGENTS.md) for the dev/build topology.

| Project or folder | Responsibility |
|---|---|
| `deeplynx.UI/src/router.tsx` | The route table (`createBrowserRouter`) — path, loader, and element for every route. |
| `deeplynx.UI/src/router/adapters` | One adapter per route: a `loader` that fetches/redirects (the 1:1 replacement for a Next.js server `page.tsx`), plus a thin default-exported component that reads `useLoaderData()` and renders the unchanged `*Client.tsx`. |
| `deeplynx.UI/src/router/layouts.tsx`, `authGuard.ts`, `session.ts` | Shared route layouts, the session-required loader guard, and cookie/session read helpers used by adapters. |
| `deeplynx.UI/src/app` | Client components, providers, hooks, services, schemas, and page-specific UI. Route groups such as `(home)`, `(login)`, `(orgSelection)` are still used as organizing folders even though they no longer map to Next.js route groups. |
| `deeplynx.UI/src/app/(home)` | Authenticated application UI, shared shell components, project pages, management pages, graph views, records, upload center, and similar workspace flows. |
| `deeplynx.UI/src/app/contexts` | Global React providers such as session, language, toast, organization session, and project session. |
| `deeplynx.UI/src/app/lib/client_service` | Browser-side API service modules — the single seam all frontend API calls go through. |
| `deeplynx.UI/src/app/hooks` | Reusable hooks shared across routes and features. |
| `deeplynx.UI/src/app/schemas` | Shared validation schemas. |
| `deeplynx.UI/src/app/globals.css` | Tailwind import, DaisyUI theme definitions, theme variables, and global styles. |
| `deeplynx.UI/styles` | Additional global styles for third-party UI such as Shepherd tours. |
| `deeplynx.UI/server` | Express host: `@auth/express` auth routes, residual insight/oauth/logo routes, static SPA serving. Not part of the browser bundle. |
| `deeplynx.UI/tests` | Playwright end-to-end and UI behavior tests. |
| `deeplynx.docs` | Separate documentation site. Do not place primary application UI here. |

## Route and Component Organization

Use `src/router.tsx` and `src/router/adapters` as the main routing boundary, and keep the existing `src/app` feature folders as the organizing boundary for UI:

- Add a new route by adding an entry to `src/router.tsx` and a corresponding adapter in `src/router/adapters`.
- Keep an adapter's `loader` focused on route composition, data loading, and redirect/not-found logic — the same responsibilities a Next.js server `page.tsx` used to have.
- Keep interactive workflow logic in the existing named client components such as `ProjectDetailClient`, `UploadCenterClient`, or `RecordViewClient`. Adapters should stay thin: read `useLoaderData()` and render the client component.
- Keep route-specific helper components next to the feature they belong to under `src/app/(home)/...`.
- Put components reused by multiple home routes in `src/app/(home)/components`.
- Put feature-specific components in a `components` folder under the feature route.
- Name React components with `PascalCase`.
- Name hooks with `use` prefixes and keep them in `src/app/hooks` when shared.
- Prefer existing shared components before creating a new control for tables, modals, search, pagination, cards, tabs, banners, or skeletons.

Do not add new top-level UI directories unless the component is genuinely shared across features and does not belong under an existing `src/app` feature folder.

## Adapter and Client Component Rules

Every route's data loading and redirect/not-found logic belongs in its adapter's `loader` function in `src/router/adapters`, not in the client component. This mirrors the boundary the old Next.js server `page.tsx` files used to enforce:

- A `loader` may read cookies/session via `src/router/session.ts`, call `client_service` functions, and `throw redirect(...)` — but must not touch the DOM, React state, or browser-only APIs.
- The adapter's default-exported component should do nothing but call `useLoaderData()` and pass the result as props into the existing `*Client.tsx` component. Do not move business logic into the adapter component itself.
- Client components (`*Client.tsx` and the rest of `src/app`) may use `useState`, `useEffect`, and other React hooks, `useSafeSession` for auth state, contexts from `src/app/contexts`, browser storage/DOM APIs, and services from `src/app/lib/client_service`.
- Navigation-related Next.js APIs (`next/navigation`, `next/link`, `next/image`) are still imported by existing components; they resolve through the compatibility shims in `src/compat` rather than the real `next` package. Prefer these existing imports over introducing `react-router-dom`'s equivalents directly, to keep components consistent with the rest of the codebase.
- Server-only concerns (secrets, internal backend URLs) belong in `server/`, never in `src/app` or any adapter — nothing under `src/router` or `src/app` runs outside the browser bundle.

Do not fetch data or perform redirects from inside a client component when an adapter loader already owns that route. Do not read server-only environment variables from any file under `src/app` or `src/router`.

## Data Access

Keep API access behind service modules:

- All browser and loader calls belong in `src/app/lib/client_service` — this is the single API seam for the SPA (adapters call the same `client_service` functions client components do).
- Use the existing API client wrappers (`client_service/api.ts`) rather than duplicating base URLs, headers, token handling, or response parsing.
- Keep service functions named after the user action or API behavior they represent.
- Return typed DTOs from service functions where practical.
- Keep parsing and validation close to service boundaries when the data shape is uncertain.

Routes, adapters, and components should not hand-roll `fetch` or `axios` calls when a service module exists for the domain.

### API Version Configuration

Keep the Nexus API base path separate from its URL-segment version. Local UI
configuration should use:

```dotenv
NEXT_PUBLIC_API_URL=http://localhost:5095/api
NEXT_PUBLIC_API_VERSION=v2
BACKEND_BASE_URL=http://localhost:5095/api
```

- `NEXT_PUBLIC_API_URL` is the browser-visible API base path.
- `NEXT_PUBLIC_API_VERSION` selects the default API version and falls back to
  `v1` when it is missing or empty.
- `BACKEND_BASE_URL` is the server-only API base path and may use an internal
  hostname in deployed environments.
- API versions must be `v` followed by a positive integer, such as `v1`, `v2`,
  or `v12`.
- `NEXT_PUBLIC_*` settings must be supplied when building the Next.js UI image.

Use `withNexusApiVersion` from `src/app/lib/api-version.ts` to construct regular
versioned API base URLs. Do not concatenate `/api/v1`, `/v2`, or another version
segment in components, services, routes, or tests.

```ts
withNexusApiVersion(baseUrl); // configured version, with v1 fallback
```

Service modules use the single shared client from
`src/app/lib/client_service/api.ts`:

```ts
import api from "./api";

api.get("/projects"); // deployment-wide configured API version
```

Do not create per-service version clients or select versions inside service
modules. The UI targets one API version per deployment. The backend must expose
a complete surface for that version, including unchanged functionality, while
preserving older versions for older consumers. When changing the configured UI
version, update affected DTOs, error handling, and tests as one reviewed
contract cutover.

Playwright tests that call the backend directly must use `testApiUrl` from
`tests/api-url.ts`. This keeps setup, RBAC, Insight, upload, and future tests on
the same deployment-wide API version as the UI. Do not declare test-local
backend base URLs or embed a version in test request strings.

Routes whose layout differs from `/api/{version}`, such as Scalar's
`/api/scalar/{version}` route, use their dedicated shared URL helper. Use
`getNexusScalarUrl` for Scalar rather than appending `/scalar` to
`withNexusApiVersion`, which produces the wrong route order. Server routes use
`backendApiUrl` to append endpoint paths to the configured versioned backend
base URL.

## State and Context

Use the existing providers in `src/app/contexts` for app-wide state:

- `ClientProviders` wraps session, language, toast, and global toaster behavior.
- `OrganizationSessionProvider` owns selected organization state.
- `ProjectSessionProvider` owns selected project state.
- `LanguageProvider` owns translations.
- `ToastProvider` owns shared toast interactions.

Prefer local component state for temporary UI state such as modal visibility, current tab, local filters, and draft form values. Promote state to a context only when multiple unrelated areas of the app need to read or write the same value.

When switching organizations, clear project-specific state before redirecting to organization-scoped views.

## Theming, Styles, and Colors

The UI is theme-driven. Components should describe their visual intent with DaisyUI and Tailwind theme tokens rather than fixed colors.

Themes are defined in `src/app/globals.css` through DaisyUI theme blocks. Each organization theme has a light and dark variant, such as `default` and `default-dark`. The root layout sets `data-theme` before hydration based on:

- `dlx-theme-mode` in local storage.
- `organizationSession.themeName`.
- The supported organization themes.

### Style Sources

Use Tailwind utility classes and DaisyUI component classes as the default styling layer.

Preferred style sources, in order:

1. Existing shared component variants.
2. DaisyUI component classes such as `btn`, `modal`, `dropdown`, `menu`, `table`, `card`, `badge`, `alert`, `loading`, and `join`.
3. Tailwind utilities using theme tokens.
4. Small component-scoped class combinations.
5. Global CSS only for theme definitions, third-party overrides, or behavior that cannot reasonably live on a component.

Do not add separate CSS files for routine component styling. Prefer class names in the component unless the style is reused globally or must target a third-party library.

### Color Tokens

Use theme tokens instead of hard-coded colors:

| Intent | Preferred classes |
|---|---|
| Page background | `bg-base-100` |
| Subtle surface | `bg-base-200` |
| Stronger surface or divider area | `bg-base-300` |
| Default text | `text-base-content` |
| Primary action | `btn-primary`, `bg-primary`, `text-primary`, `border-primary` |
| Text on primary action | `text-primary-content` |
| Secondary action or emphasis | `btn-secondary`, `bg-secondary`, `text-secondary` |
| Neutral header or shell area | `bg-neutral`, `text-neutral-content` |
| Borders and separators | `border-base-300/50`, `divide-base-300/50` |
| Success state | `btn-success`, `text-success`, `bg-success` |
| Warning state | `btn-warning`, `text-warning`, `bg-warning` |
| Error or destructive state | `btn-error`, `text-error`, `bg-error` |
| Informational state | `btn-info`, `text-info`, `bg-info` |

Hard-coded colors such as `text-black`, `text-white`, hex values, RGB values, and arbitrary color utilities should be rare. They are acceptable only when the element must intentionally ignore organization themes, such as a brand asset, uploaded logo container, chart palette, or third-party override.

When a custom color is needed across the app, add a named CSS variable to every relevant DaisyUI theme block in `globals.css` and use that variable through a class or component abstraction. Do not add a one-off color to a single component and then repeat it elsewhere.

### Theme-Safe Component Rules

When adding or changing UI:

- Test in light and dark mode.
- Check at least the default organization theme and one non-default organization theme.
- Use `base`, `primary`, `secondary`, `accent`, `neutral`, `info`, `success`, `warning`, and `error` tokens according to intent.
- Keep custom CSS based on active theme variables where possible.
- Do not assume `default` is the only visual surface.
- Add new theme variables to every light and dark variant if the variable is required globally.
- Keep contrast readable for normal text, disabled text, table rows, form controls, badges, and buttons.

### Styling Specific UI Patterns

Use the same visual language throughout the app:

- Use `btn-primary` for the main action in a workflow.
- Use neutral or ghost buttons for secondary actions.
- Use `btn-error` or `text-error` for destructive actions.
- Use `bg-base-100` for page-level surfaces and `bg-base-200` or `bg-base-300` for nested panels, table headers, filters, and subtle groupings.
- Use softer base borders such as `border-base-300/50` and `divide-base-300/50` for routine borders and separators.
- Use stronger borders such as `border-base-300`, `border-primary`, or `border-error` only when the border communicates structure, selection, focus, or state.
- Use `rounded-box` or existing DaisyUI radius tokens instead of hard-coded radius values unless matching a specific shared component.
- Use spacing utilities consistently, especially `gap-*`, `p-*`, and `space-y-*`, rather than ad hoc margins between every child.

If a component needs special styling because it is a graph, chart, code-like panel, or third-party widget, isolate that styling behind a named component or a small global override and document why token classes are not enough.

## Layout and Responsive Behavior

DeepLynx is an operational application. Favor dense, scannable, work-focused layouts over marketing-style presentation.

Use these patterns:

- Keep primary actions close to the workflow they affect.
- Use responsive flex/grid layouts with explicit gaps.
- Use `min-w-0`, `truncate`, and `max-w-*` for organization names, project names, filenames, and table controls that may contain long text.
- Use fixed or bounded dimensions for icon buttons, avatars, table controls, and toolbars so loading states and labels do not shift the layout.
- Keep mobile navigation usable through the existing `LayoutShell` and side menu patterns.
- Preserve visible focus states and keyboard reachability for interactive controls.

Do not nest cards inside cards unless the inner card is a repeated item or a modal body that needs its own frame.

## Components and Interaction Patterns

Use the established control vocabulary:

- Buttons: DaisyUI `btn` variants with icons from `@heroicons/react` when the action benefits from an icon.
- Modals: native `dialog` with DaisyUI `modal` and `modal-box`.
- Tables: reuse `GenericTable` or feature-specific table components before building a new table.
- Search: reuse `SearchInput`, `SearchBar`, or `AdvancedSearchBar` where appropriate.
- Pagination: reuse existing pagination controls or match the `join-item btn` pattern.
- Loading: use `loading`, skeleton components, or route-level `loading.tsx` files.
- Empty states: show a concise explanation and the next available action.
- Confirmation: use existing modal patterns for destructive or irreversible actions.

Buttons should declare `type="button"` unless they intentionally submit a form. Icon-only buttons must have an accessible name with `aria-label` or visible text.

## Forms and Validation

Forms should be predictable and resilient:

- Use controlled inputs when the component needs validation, conditional UI, or submit-time payload construction.
- Keep labels, placeholders, and button text clear and translatable.
- Disable submit actions while a request is in flight.
- Show errors near the affected field when possible.
- Use `zod` schemas for shared or non-trivial validation.
- Keep payload construction close to the service call so route IDs and context values are easy to audit.

Do not rely only on placeholders when a form is complex or the user may need persistent field meaning after typing.

## Translations and Copy

Use `useLanguage` and the shared translations where text is already represented in `src/app/lib/translations.ts`.

When adding user-facing copy:

- Prefer short, direct labels.
- Add translation entries for repeated or navigational text.
- Keep table headers, actions, modal titles, and status text consistent with nearby features.
- Avoid embedding long explanatory text inside dense workflow surfaces.

## Errors, Toasts, and Loading States

Every async user action should have an intentional result state:

- Show a loading spinner, disabled action, skeleton, or route loading state while work is pending.
- Report success through an existing toast or local confirmation when the outcome is not obvious.
- Parse and display client-safe API errors with existing error helpers where available.
- Log unexpected client errors only when it helps debugging; do not expose raw stack traces to users.
- Keep destructive failures recoverable by preserving the user's draft state when practical.

## Accessibility

Use semantic HTML and accessible component behavior:

- Prefer real `button`, `a`, `input`, `select`, `textarea`, `table`, and `dialog` elements.
- Use `Link` from `next/link` for navigation (resolved via the `src/compat` shim to React Router's `Link`, not the real Next.js package).
- Give icon-only controls an accessible name.
- Keep keyboard navigation working for dropdowns, modals, tabs, and menus.
- Do not remove focus outlines unless replacing them with an equally visible focus style.
- Associate labels with inputs for non-trivial forms.
- Ensure theme colors maintain readable contrast in light and dark variants.

## TypeScript

Keep TypeScript useful without overcomplicating components:

- Type component props with `type` or `interface`.
- Reuse DTO types from the existing frontend type folders when available.
- Avoid `any`; use `unknown` at boundaries and narrow it.
- Keep generics for reusable components such as tables, selectors, and hooks.
- Prefer derived types over duplicate hand-written shapes when the source type is local and stable.
- Keep optional values explicit with `null` or `undefined` according to the API contract being consumed.

## Testing

Frontend tests live in `deeplynx.UI/tests` and use Playwright.

Add or update tests when changing:

- Login, organization selection, or route guards.
- Project, record, upload, graph, management, settings, or RBAC flows.
- Modals, destructive actions, or multi-step workflows.
- Client/service behavior that affects navigation or persisted UI state.
- Bug fixes that can regress through normal user interaction.

Prefer user-visible locators:

- `getByRole` for buttons, links, dialogs, and form controls.
- Labels and accessible names for fields.
- Stable `data-*` attributes only for app-specific hooks such as tours or complex controls.

Run targeted tests during development and the broader suite before submitting significant UI changes:

```bash
cd deeplynx.UI
npm run test:unit
npm run test:e2e
npm run test
```

`npm run test` runs the focused unit suite before the Playwright end-to-end
suite. Keep API URL, authentication interceptor, session deduplication, and API
error behavior covered in `tests/unit`; these tests do not start a browser or
development server.

## Local Development Commands

From `deeplynx.UI`:

```bash
npm run dev
npm run build
npm run lint
npm run test
```

Use `npm run all` when you need both the UI and docs app running together.

## Pull Request Checklist

Before submitting frontend changes:

- The route or component follows the existing App Router organization.
- Server and client component boundaries are intentional.
- API calls go through the correct service module.
- New UI uses DaisyUI/Tailwind theme tokens and works in light and dark mode.
- Long names, filenames, and table content do not break the layout.
- Loading, empty, success, and error states are handled.
- User-facing copy is consistent and translated where appropriate.
- Keyboard and screen reader behavior are not regressed.
- Relevant Playwright tests are added or updated.
- `npm run build`, `npm run lint`, and relevant Playwright tests have been run when practical.
