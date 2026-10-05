// src/core/router/routeTable.tsx
//
// The single place every route in the app is declared. routes.tsx turns
// this tree into the react-router RouteObject[] the browser router runs;
// paths.ts walks the same tree to generate a type-checked link builder per
// named route. Add, rename or move a route here only — nothing else should
// ever restate a path segment.
//
// Kept free of browser-only side effects (no `window`, no component bodies
// that run on import) so it can be imported under Node by the Playwright
// unit tests that exercise the generated path builders.
import type { LazyRouteFunction, LoaderFunction, RouteObject } from "react-router-dom";

import { requireSession } from "@/core/router/authGuard";
import RouteFallback from "@/core/router/RouteFallback";
import NotFound from "@/core/router/NotFound";
import DeviceVerificationPage from "@/features/auth/oauth/device/verify/VerifyPage";

export interface RouteNode {
  path?: string;
  index?: true;
  loader?: LoaderFunction;
  HydrateFallback?: RouteObject["HydrateFallback"];
  element?: RouteObject["element"];
  lazy?: LazyRouteFunction<RouteObject>;
  children?: Record<string, RouteNode>;
}

// `as const` so every `path`/`index` literal is preserved for paths.ts's
// type-level pattern derivation instead of widening to `string`/`boolean`.
export const routeTable = {
  home: {
    // layouts.tsx is reached through `lazy`, not a static import: it reads
    // PATTERNS from paths.ts, which is generated from this table, and a
    // static import here would make that a module cycle.
    path: "/",
    loader: requireSession,
    HydrateFallback: RouteFallback,
    lazy: () => import("@/core/router/layouts").then((m) => ({ Component: m.HomeLayout })),
    children: {
      dashboard: {
        // Loader-only: the dashboard itself now lives at the org-scoped
        // `organizationDashboard` index. "/" stays a valid entry point (lots
        // of call sites push it after login / logout / org switch) and just
        // forwards to the active org's dashboard.
        index: true,
        lazy: () =>
          import("@/features/dashboard/HomeRedirectRoute").then((m) => ({
            loader: m.homeRedirectLoader,
          })),
      },
      organization: {
        path: "organizations/:orgId",
        lazy: () =>
          import("@/features/organizations/OrganizationLayoutRoute").then((m) => ({
            loader: m.organizationLayoutLoader,
          })),
        children: {
          organizationDashboard: {
            index: true,
            lazy: () =>
              import("@/features/dashboard/OrganizationDashboardRoute").then((m) => ({
                Component: m.default,
                loader: m.organizationDashboardLoader,
              })),
          },
          organizationManagement: {
            path: "organization_management",
            lazy: () =>
              import("@/features/organizations/OrganizationManagementRoute").then((m) => ({
                Component: m.default,
                loader: m.organizationManagementLoader,
              })),
          },
          allRecords: {
            path: "data_catalog/all_records",
            lazy: () =>
              import("@/features/data-catalog/all-records/AllRecordsRoute").then((m) => ({
                Component: m.default,
                loader: m.allRecordsLoader,
              })),
          },
          queryBuilder: {
            path: "data_catalog/query_builder",
            lazy: () =>
              import("@/features/data-catalog/query-builder/QueryBuilderRoute").then((m) => ({
                Component: m.default,
                loader: m.queryBuilderLoader,
              })),
          },
          eventManagement: {
            path: "event_management",
            lazy: () =>
              import("@/features/event-management/EventManagementRoute").then((m) => ({
                Component: m.default,
                loader: m.eventManagementLoader,
              })),
          },
          project: {
            path: "projects/:projectId",
            lazy: () =>
              import("@/features/projects/ProjectLayoutRoute").then((m) => ({
                loader: m.projectLayoutLoader,
              })),
            children: {
              projectDetail: {
                index: true,
                lazy: () =>
                  import("@/features/projects/detail/ProjectDetailRoute").then((m) => ({
                    Component: m.default,
                    loader: m.projectDetailLoader,
                  })),
              },
              projectSettings: {
                path: "project_settings",
                lazy: () =>
                  import("@/features/projects/detail/project-settings/ProjectSettingsRoute").then(
                    (m) => ({
                      Component: m.default,
                      loader: m.projectSettingsLoader,
                    }),
                  ),
              },
              projectRoles: {
                path: "project_settings/project_roles",
                lazy: () =>
                  import(
                    "@/features/projects/detail/project-settings/project-roles/ProjectRolesRoute"
                  ).then((m) => ({ Component: m.default })),
              },
              newProjectRole: {
                path: "project_settings/project_roles/new_role",
                lazy: () =>
                  import(
                    "@/features/projects/detail/project-settings/project-roles/NewRoleRoute"
                  ).then((m) => ({ Component: m.default })),
              },
              projectManagement: {
                path: "project_management",
                lazy: () =>
                  import("@/features/projects/management/ProjectManagementRoute").then((m) => ({
                    Component: m.default,
                    loader: m.projectManagementLoader,
                  })),
              },
              record: {
                path: "records/:recordId",
                lazy: () =>
                  import("@/features/records/RecordRoute").then((m) => ({
                    Component: m.default,
                    loader: m.recordLoader,
                  })),
              },
              recordCollections: {
                path: "record_collections",
                lazy: () =>
                  import("@/features/record-collections/RecordCollectionsRoute").then((m) => ({
                    Component: m.default,
                    loader: m.recordCollectionsLoader,
                  })),
              },
              recordCollection: {
                path: "record_collections/:collectionId",
                lazy: () =>
                  import(
                    "@/features/record-collections/collection-details/CollectionDetailsRoute"
                  ).then((m) => ({
                    Component: m.default,
                    loader: m.collectionDetailsLoader,
                  })),
              },
              newRecordCollection: {
                path: "record_collections/new_collection",
                lazy: () =>
                  import("@/features/record-collections/new-collection/NewCollectionRoute").then(
                    (m) => ({
                      Component: m.default,
                      loader: m.newCollectionLoader,
                    }),
                  ),
              },
              uploadCenter: {
                path: "upload_center",
                lazy: () =>
                  import("@/features/upload-center/UploadCenterRoute").then((m) => ({
                    Component: m.default,
                  })),
              },
              run: {
                // Feature-flag redirect (see RunClient.tsx's exported `runLoader`).
                path: "run",
                lazy: () =>
                  import("@/features/run/RunClient").then((m) => ({
                    Component: m.default,
                    loader: m.runLoader,
                  })),
              },
              latticeDecisions: {
                path: "lattice/decisions",
                lazy: () =>
                  import("@/features/lattice/decisions/DecisionsPage").then((m) => ({
                    Component: m.default,
                  })),
              },
              dataSchema: {
                path: "data_schema",
                lazy: () =>
                  import("@/features/data-schema/DataSchemaRoute").then((m) => ({
                    Component: m.default,
                  })),
              },
              projectInsight: {
                // Feature-flag redirect (see ProjectInsightClientView.tsx's
                // exported `projectInsightLoader`).
                path: "project_insight",
                lazy: () =>
                  import("@/features/projects/insight/ProjectInsightClientView").then((m) => ({
                    Component: m.default,
                    loader: m.projectInsightLoader,
                  })),
              },
            },
          },
        },
      },
      siteManagement: {
        path: "site_management",
        lazy: () =>
          import("@/features/site-management/SiteManagementRoute").then((m) => ({
            Component: m.default,
            loader: m.siteManagementLoader,
          })),
      },
      unauthorized: {
        path: "unauthorized",
        lazy: () =>
          import("@/features/unauthorized/UnauthorizedPage").then((m) => ({
            Component: m.default,
          })),
      },
      settings: {
        path: "settings",
        lazy: () =>
          import("@/features/settings/SettingsPage").then((m) => ({
            Component: m.default,
          })),
      },
    },
  },
  selectOrg: {
    path: "/select-org",
    loader: requireSession,
    HydrateFallback: RouteFallback,
    lazy: () =>
      import("@/core/router/layouts").then((m) => ({ Component: m.OrgSelectionLayout })),
    children: {
      selectOrgIndex: {
        index: true,
        lazy: () =>
          import("@/features/auth/select-org/SelectOrgRoute").then((m) => ({
            Component: m.default,
            loader: m.selectOrgLoader,
          })),
      },
    },
  },
  // (login) route group has no layout of its own in the Next app — renders
  // under the root layout only, so no wrapping infrastructure layout here.
  loginSignin: {
    path: "/login/signin",
    lazy: () =>
      import("@/features/auth/login/signin/SigninPage").then((m) => ({
        Component: m.default,
      })),
  },
  loginError: {
    path: "/login/error",
    lazy: () =>
      import("@/features/auth/login/error/ErrorPage").then((m) => ({
        Component: m.default,
      })),
  },
  oauthDeviceVerify: {
    // DeviceVerificationPage stays a static import: it needs the requireSession
    // loader on the same route object, and react-router doesn't allow mixing
    // `element` with `lazy` on one route — the page itself is small, so
    // there's little to gain from splitting it out.
    path: "/oauth/device/verify",
    loader: requireSession,
    HydrateFallback: RouteFallback,
    element: <DeviceVerificationPage />,
  },
  notFound: {
    path: "*",
    element: <NotFound />,
  },
} as const satisfies Record<string, RouteNode>;

export type RouteTable = typeof routeTable;
