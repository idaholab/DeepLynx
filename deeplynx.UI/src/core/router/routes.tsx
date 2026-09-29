import { createBrowserRouter, redirect } from "react-router-dom";

import { isRunHidden, isInsightHidden } from "@/shared/lib/featureFlags";
import { requireSession } from "@/core/router/authGuard";
import {
  HomeLayout,
  OrgSelectionLayout,
  OrganizationLayout,
  ProjectLayout,
} from "@/core/router/layouts";
import { projectPath } from "@/core/router/paths";
import { organizationLayoutLoader } from "@/features/organizations/OrganizationLayoutRoute";
import { projectLayoutLoader } from "@/features/projects/ProjectLayoutRoute";

import DeviceVerificationPage from "@/features/auth/oauth/device/verify/VerifyPage";

import NotFound from "@/core/router/NotFound";
import RouteFallback from "@/core/router/RouteFallback";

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
          import("@/features/dashboard/HomeRoute").then((m) => ({
            Component: m.default,
            loader: m.homeLoader,
          })),
      },
      {
        path: "organizations/:orgId",
        element: <OrganizationLayout />,
        loader: organizationLayoutLoader,
        children: [
          {
            index: true,
            lazy: () =>
              import("@/features/organizations/OrganizationManagementRoute").then((m) => ({
                Component: m.default,
                loader: m.organizationManagementLoader,
              })),
          },
          {
            path: "data_catalog/all_records",
            lazy: () =>
              import("@/features/data-catalog/all-records/AllRecordsRoute").then((m) => ({
                Component: m.default,
                loader: m.allRecordsLoader,
              })),
          },
          {
            path: "data_catalog/query_builder",
            lazy: () =>
              import("@/features/data-catalog/query-builder/QueryBuilderRoute").then((m) => ({
                Component: m.default,
                loader: m.queryBuilderLoader,
              })),
          },
          {
            path: "event_management",
            lazy: () =>
              import("@/features/event-management/EventManagementRoute").then((m) => ({
                Component: m.default,
                loader: m.eventManagementLoader,
              })),
          },
          {
            path: "projects/:projectId",
            element: <ProjectLayout />,
            loader: projectLayoutLoader,
            children: [
              {
                index: true,
                lazy: () =>
                  import("@/features/projects/detail/ProjectDetailRoute").then((m) => ({
                    Component: m.default,
                    loader: m.projectDetailLoader,
                  })),
              },
              {
                path: "project_settings",
                lazy: () =>
                  import("@/features/projects/detail/project-settings/ProjectSettingsRoute").then((m) => ({
                    Component: m.default,
                    loader: m.projectSettingsLoader,
                  })),
              },
              {
                path: "project_settings/project_roles",
                lazy: () =>
                  import("@/features/projects/detail/project-settings/project-roles/ProjectRolesRoute").then((m) => ({
                    Component: m.default,
                  })),
              },
              {
                path: "project_settings/project_roles/new_role",
                lazy: () =>
                  import("@/features/projects/detail/project-settings/project-roles/NewRoleRoute").then((m) => ({
                    Component: m.default,
                  })),
              },
              {
                path: "project_management",
                lazy: () =>
                  import("@/features/projects/management/ProjectManagementRoute").then((m) => ({
                    Component: m.default,
                    loader: m.projectManagementLoader,
                  })),
              },
              {
                path: "records/:recordId",
                lazy: () =>
                  import("@/features/records/RecordRoute").then((m) => ({
                    Component: m.default,
                    loader: m.recordLoader,
                  })),
              },
              {
                path: "record_collections",
                lazy: () =>
                  import("@/features/record-collections/RecordCollectionsRoute").then((m) => ({
                    Component: m.default,
                    loader: m.recordCollectionsLoader,
                  })),
              },
              {
                path: "record_collections/:collectionId",
                lazy: () =>
                  import("@/features/record-collections/collection-details/CollectionDetailsRoute").then((m) => ({
                    Component: m.default,
                    loader: m.collectionDetailsLoader,
                  })),
              },
              {
                path: "record_collections/new_collection",
                lazy: () =>
                  import("@/features/record-collections/new-collection/NewCollectionRoute").then((m) => ({
                    Component: m.default,
                    loader: m.newCollectionLoader,
                  })),
              },
              {
                path: "upload_center",
                lazy: () =>
                  import("@/features/upload-center/UploadCenterRoute").then((m) => ({
                    Component: m.default,
                  })),
              },
              {
                // page.tsx today: `if (isRunHidden()) redirect("/"); return <RunClient/>`.
                // isRunHidden() is a static, browser-safe flag — kept as a plain
                // function so the redirect check itself stays in the main bundle;
                // only RunClient (the heavy part) loads lazily. Redirect target is
                // now the owning project page rather than "/" since "/" no longer
                // carries any org/project context to fall back into.
                path: "run",
                lazy: () =>
                  import("@/features/run/RunClient").then((m) => ({
                    Component: m.default,
                    loader: ({ params }) =>
                      isRunHidden()
                        ? redirect(projectPath(params.orgId!, params.projectId!))
                        : null,
                  })),
              },
              {
                path: "lattice/decisions",
                lazy: () =>
                  import("@/features/lattice/decisions/DecisionsPage").then((m) => ({
                    Component: m.default,
                  })),
              },
              {
                path: "data_schema",
                lazy: () =>
                  import("@/features/data-schema/DataSchemaRoute").then((m) => ({
                    Component: m.default,
                  })),
              },
              {
                // page.tsx today: `if (isInsightHidden()) redirect("/"); return <ProjectInsightClientView/>`.
                path: "project_insight",
                lazy: () =>
                  import("@/features/projects/insight/ProjectInsightClientView").then((m) => ({
                    Component: m.default,
                    loader: ({ params }) =>
                      isInsightHidden()
                        ? redirect(projectPath(params.orgId!, params.projectId!))
                        : null,
                  })),
              },
            ],
          },
        ],
      },
      {
        path: "site_management",
        lazy: () =>
          import("@/features/site-management/SiteManagementRoute").then((m) => ({
            Component: m.default,
            loader: m.siteManagementLoader,
          })),
      },
      {
        path: "unauthorized",
        lazy: () =>
          import("@/features/unauthorized/UnauthorizedPage").then((m) => ({
            Component: m.default,
          })),
      },
      {
        path: "settings",
        lazy: () =>
          import("@/features/settings/SettingsPage").then((m) => ({
            Component: m.default,
          })),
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
          import("@/features/auth/select-org/SelectOrgRoute").then((m) => ({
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
      import("@/features/auth/login/signin/SigninPage").then((m) => ({
        Component: m.default,
      })),
  },
  {
    path: "/login/error",
    lazy: () =>
      import("@/features/auth/login/error/ErrorPage").then((m) => ({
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
