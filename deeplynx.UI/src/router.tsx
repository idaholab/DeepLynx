import { createBrowserRouter, redirect } from "react-router-dom";

import { isRunHidden, isInsightHidden } from "./app/lib/feature_flags";
import { requireSession } from "./router/authGuard";
import { HomeLayout, OrgSelectionLayout } from "./router/layouts";

import LatticeDecisionsPage from "./app/(home)/lattice/decisions/page";
import UnauthorizedPage from "./app/(home)/unauthorized/page";
import SettingsPage from "./app/(home)/settings/page";
import RunClient from "./app/(home)/run/RunClient";
import ProjectInsightClientView from "./app/(home)/project_insight/ProjectInsightClientView";
import SigninPage from "./app/(login)/login/signin/page";
import LoginErrorPage from "./app/(login)/login/error/page";
import DeviceVerificationPage from "./app/(login)/oauth/device/verify/page";

import NotFound from "./router/NotFound";
import RouteFallback from "./router/RouteFallback";

import HomeAdapter, { homeLoader } from "./router/adapters/HomeAdapter";
import AllRecordsAdapter, { allRecordsLoader } from "./router/adapters/AllRecordsAdapter";
import QueryBuilderAdapter, { queryBuilderLoader } from "./router/adapters/QueryBuilderAdapter";
import DataSchemaAdapter from "./router/adapters/DataSchemaAdapter";
import EventManagementAdapter, { eventManagementLoader } from "./router/adapters/EventManagementAdapter";
import OrganizationManagementAdapter, {
  organizationManagementLoader,
} from "./router/adapters/OrganizationManagementAdapter";
import ProjectDetailAdapter, { projectDetailLoader } from "./router/adapters/ProjectDetailAdapter";
import ProjectSettingsAdapter, { projectSettingsLoader } from "./router/adapters/ProjectSettingsAdapter";
import ProjectRolesAdapter from "./router/adapters/ProjectRolesAdapter";
import NewRoleAdapter from "./router/adapters/NewRoleAdapter";
import ProjectManagementAdapter, {
  projectManagementLoader,
} from "./router/adapters/ProjectManagementAdapter";
import RecordAdapter from "./router/adapters/RecordAdapter";
import RecordCollectionsAdapter, {
  recordCollectionsLoader,
} from "./router/adapters/RecordCollectionsAdapter";
import CollectionDetailsAdapter, {
  collectionDetailsLoader,
} from "./router/adapters/CollectionDetailsAdapter";
import NewCollectionAdapter, { newCollectionLoader } from "./router/adapters/NewCollectionAdapter";
import SiteManagementAdapter, { siteManagementLoader } from "./router/adapters/SiteManagementAdapter";
import TimeseriesViewerAdapter, {
  timeseriesViewerLoader,
} from "./router/adapters/TimeseriesViewerAdapter";
import UploadCenterAdapter from "./router/adapters/UploadCenterAdapter";
import SelectOrgAdapter, { selectOrgLoader } from "./router/adapters/SelectOrgAdapter";

export const router = createBrowserRouter([
  {
    path: "/",
    element: <HomeLayout />,
    loader: requireSession,
    HydrateFallback: RouteFallback,
    children: [
      { index: true, loader: homeLoader, element: <HomeAdapter /> },
      {
        path: "data_catalog/all_records",
        loader: allRecordsLoader,
        element: <AllRecordsAdapter />,
      },
      {
        path: "data_catalog/query_builder",
        loader: queryBuilderLoader,
        element: <QueryBuilderAdapter />,
      },
      { path: "data_schema", element: <DataSchemaAdapter /> },
      {
        path: "event_management",
        loader: eventManagementLoader,
        element: <EventManagementAdapter />,
      },
      {
        path: "organization_management",
        loader: organizationManagementLoader,
        element: <OrganizationManagementAdapter />,
      },
      {
        path: "project/:id",
        loader: projectDetailLoader,
        element: <ProjectDetailAdapter />,
      },
      {
        path: "project/:id/project_settings",
        loader: projectSettingsLoader,
        element: <ProjectSettingsAdapter />,
      },
      {
        path: "project/:id/project_settings/project_roles",
        element: <ProjectRolesAdapter />,
      },
      {
        path: "project/:id/project_settings/project_roles/new_role",
        element: <NewRoleAdapter />,
      },
      {
        path: "project_management/:id",
        loader: projectManagementLoader,
        element: <ProjectManagementAdapter />,
      },
      { path: "record", element: <RecordAdapter /> },
      {
        path: "record_collections",
        loader: recordCollectionsLoader,
        element: <RecordCollectionsAdapter />,
      },
      {
        path: "record_collections/:collectionId",
        loader: collectionDetailsLoader,
        element: <CollectionDetailsAdapter />,
      },
      {
        path: "record_collections/new_collection",
        loader: newCollectionLoader,
        element: <NewCollectionAdapter />,
      },
      {
        path: "site_management",
        loader: siteManagementLoader,
        element: <SiteManagementAdapter />,
      },
      {
        path: "timeseries_viewer",
        loader: timeseriesViewerLoader,
        element: <TimeseriesViewerAdapter />,
      },
      { path: "upload_center", element: <UploadCenterAdapter /> },
      { path: "lattice/decisions", element: <LatticeDecisionsPage /> },
      { path: "unauthorized", element: <UnauthorizedPage /> },
      { path: "settings", element: <SettingsPage /> },
      {
        // page.tsx today: `if (isRunHidden()) redirect("/"); return <RunClient/>`.
        // isRunHidden() is a static, browser-safe flag — ported as a loader
        // redirect (per this plan's guidance to prefer loaders over redirect()
        // shims) rather than importing the server-flavored page.tsx.
        path: "run",
        loader: () => (isRunHidden() ? redirect("/") : null),
        element: <RunClient />,
      },
      {
        // page.tsx today: `if (isInsightHidden()) redirect("/"); return <ProjectInsightClientView/>`.
        path: "project_insight",
        loader: () => (isInsightHidden() ? redirect("/") : null),
        element: <ProjectInsightClientView />,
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
    children: [{ index: true, loader: selectOrgLoader, element: <SelectOrgAdapter /> }],
  },
  // (login) route group has no layout of its own in the Next app — renders
  // under the root layout only, so no wrapping infrastructure layout here.
  { path: "/login/signin", element: <SigninPage /> },
  { path: "/login/error", element: <LoginErrorPage /> },
  {
    path: "/oauth/device/verify",
    loader: requireSession,
    HydrateFallback: RouteFallback,
    element: <DeviceVerificationPage />,
  },
  { path: "*", element: <NotFound /> },
]);
