import { createBrowserRouter, redirect } from "react-router-dom";

import { isRunHidden, isInsightHidden } from "./app/lib/feature_flags";
import { requireSession } from "./router/authGuard";
import { HomeLayout, OrgSelectionLayout } from "./router/layouts";

import DeviceVerificationPage from "./app/(login)/oauth/device/verify/page";

import NotFound from "./router/NotFound";
import RouteFallback from "./router/RouteFallback";

// Every leaf route below uses react-router's `lazy` route module instead of a
// static import, so Vite emits one chunk per route (loader + component
// together) instead of bundling the whole app — see AGENTS.md / the style
// guide's routing section. Do not add a static `import` for an adapter or
// *Client.tsx page back to the top of this file; that would pull it back
// into the main bundle and defeat the split.
export const router = createBrowserRouter([
  {
    path: "/",
    element: <HomeLayout />,
    loader: requireSession,
    HydrateFallback: RouteFallback,
    children: [
      {
        index: true,
        lazy: () =>
          import("./router/adapters/HomeAdapter").then((m) => ({
            Component: m.default,
            loader: m.homeLoader,
          })),
      },
      {
        path: "data_catalog/all_records",
        lazy: () =>
          import("./router/adapters/AllRecordsAdapter").then((m) => ({
            Component: m.default,
            loader: m.allRecordsLoader,
          })),
      },
      {
        path: "data_catalog/query_builder",
        lazy: () =>
          import("./router/adapters/QueryBuilderAdapter").then((m) => ({
            Component: m.default,
            loader: m.queryBuilderLoader,
          })),
      },
      {
        path: "data_schema",
        lazy: () =>
          import("./router/adapters/DataSchemaAdapter").then((m) => ({
            Component: m.default,
          })),
      },
      {
        path: "event_management",
        lazy: () =>
          import("./router/adapters/EventManagementAdapter").then((m) => ({
            Component: m.default,
            loader: m.eventManagementLoader,
          })),
      },
      {
        path: "organization_management",
        lazy: () =>
          import("./router/adapters/OrganizationManagementAdapter").then((m) => ({
            Component: m.default,
            loader: m.organizationManagementLoader,
          })),
      },
      {
        path: "project/:id",
        lazy: () =>
          import("./router/adapters/ProjectDetailAdapter").then((m) => ({
            Component: m.default,
            loader: m.projectDetailLoader,
          })),
      },
      {
        path: "project/:id/project_settings",
        lazy: () =>
          import("./router/adapters/ProjectSettingsAdapter").then((m) => ({
            Component: m.default,
            loader: m.projectSettingsLoader,
          })),
      },
      {
        path: "project/:id/project_settings/project_roles",
        lazy: () =>
          import("./router/adapters/ProjectRolesAdapter").then((m) => ({
            Component: m.default,
          })),
      },
      {
        path: "project/:id/project_settings/project_roles/new_role",
        lazy: () =>
          import("./router/adapters/NewRoleAdapter").then((m) => ({
            Component: m.default,
          })),
      },
      {
        path: "project_management/:id",
        lazy: () =>
          import("./router/adapters/ProjectManagementAdapter").then((m) => ({
            Component: m.default,
            loader: m.projectManagementLoader,
          })),
      },
      {
        path: "record",
        lazy: () =>
          import("./router/adapters/RecordAdapter").then((m) => ({
            Component: m.default,
          })),
      },
      {
        path: "record_collections",
        lazy: () =>
          import("./router/adapters/RecordCollectionsAdapter").then((m) => ({
            Component: m.default,
            loader: m.recordCollectionsLoader,
          })),
      },
      {
        path: "record_collections/:collectionId",
        lazy: () =>
          import("./router/adapters/CollectionDetailsAdapter").then((m) => ({
            Component: m.default,
            loader: m.collectionDetailsLoader,
          })),
      },
      {
        path: "record_collections/new_collection",
        lazy: () =>
          import("./router/adapters/NewCollectionAdapter").then((m) => ({
            Component: m.default,
            loader: m.newCollectionLoader,
          })),
      },
      {
        path: "site_management",
        lazy: () =>
          import("./router/adapters/SiteManagementAdapter").then((m) => ({
            Component: m.default,
            loader: m.siteManagementLoader,
          })),
      },
      {
        path: "timeseries_viewer",
        lazy: () =>
          import("./router/adapters/TimeseriesViewerAdapter").then((m) => ({
            Component: m.default,
            loader: m.timeseriesViewerLoader,
          })),
      },
      {
        path: "upload_center",
        lazy: () =>
          import("./router/adapters/UploadCenterAdapter").then((m) => ({
            Component: m.default,
          })),
      },
      {
        path: "lattice/decisions",
        lazy: () =>
          import("./app/(home)/lattice/decisions/page").then((m) => ({
            Component: m.default,
          })),
      },
      {
        path: "unauthorized",
        lazy: () =>
          import("./app/(home)/unauthorized/page").then((m) => ({
            Component: m.default,
          })),
      },
      {
        path: "settings",
        lazy: () =>
          import("./app/(home)/settings/page").then((m) => ({
            Component: m.default,
          })),
      },
      {
        // page.tsx today: `if (isRunHidden()) redirect("/"); return <RunClient/>`.
        // isRunHidden() is a static, browser-safe flag — kept as a plain
        // function so the redirect check itself stays in the main bundle;
        // only RunClient (the heavy part) loads lazily.
        path: "run",
        lazy: () =>
          import("./app/(home)/run/RunClient").then((m) => ({
            Component: m.default,
            loader: () => (isRunHidden() ? redirect("/") : null),
          })),
      },
      {
        // page.tsx today: `if (isInsightHidden()) redirect("/"); return <ProjectInsightClientView/>`.
        path: "project_insight",
        lazy: () =>
          import("./app/(home)/project_insight/ProjectInsightClientView").then((m) => ({
            Component: m.default,
            loader: () => (isInsightHidden() ? redirect("/") : null),
          })),
      },
      {
        // page.tsx today: unconditional `redirect("/")` (no [id] provided).
        path: "project_management",
        loader: () => redirect("/"),
      },
    ],
  },
  {
    path: "/select-org",
    element: <OrgSelectionLayout />,
    loader: requireSession,
    HydrateFallback: RouteFallback,
    children: [
      {
        index: true,
        lazy: () =>
          import("./router/adapters/SelectOrgAdapter").then((m) => ({
            Component: m.default,
            loader: m.selectOrgLoader,
          })),
      },
    ],
  },
  // (login) route group has no layout of its own in the Next app — renders
  // under the root layout only, so no wrapping infrastructure layout here.
  {
    path: "/login/signin",
    lazy: () =>
      import("./app/(login)/login/signin/page").then((m) => ({
        Component: m.default,
      })),
  },
  {
    path: "/login/error",
    lazy: () =>
      import("./app/(login)/login/error/page").then((m) => ({
        Component: m.default,
      })),
  },
  {
    // DeviceVerificationPage stays a static import: it needs the requireSession
    // loader on the same route object, and react-router doesn't allow mixing
    // `loader`/`element` with `lazy` on one route — the page itself is small,
    // so there's little to gain from splitting it out.
    path: "/oauth/device/verify",
    loader: requireSession,
    HydrateFallback: RouteFallback,
    element: <DeviceVerificationPage />,
  },
  { path: "*", element: <NotFound /> },
]);
