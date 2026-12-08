// tests/unit/project-optional-routes.spec.ts
//
// Search and Query Builder keep the selected project in the sidebar even though
// their URLs carry no :projectId. Every other org-level page must not.
import { expect, test } from "@playwright/test";
import { paths } from "@/core/router/paths";
import { isProjectOptionalRoute } from "@/core/router/projectOptionalRoutes";

const orgId = "42";
const projectId = "7";

test("Search and Query Builder keep the selected project", () => {
  expect(isProjectOptionalRoute(paths.allRecords({ orgId }))).toBe(true);
  expect(isProjectOptionalRoute(paths.queryBuilder({ orgId }))).toBe(true);
  expect(isProjectOptionalRoute(`${paths.allRecords({ orgId })}/`)).toBe(true);
});

test("other org-level pages do not keep the selected project", () => {
  expect(isProjectOptionalRoute(paths.organizationDashboard({ orgId }))).toBe(false);
  expect(isProjectOptionalRoute(paths.organizationManagement({ orgId }))).toBe(false);
  expect(isProjectOptionalRoute(paths.eventManagement({ orgId }))).toBe(false);
  expect(isProjectOptionalRoute(paths.siteManagement())).toBe(false);
  expect(isProjectOptionalRoute("/")).toBe(false);
});

test("project pages and empty input are not project-optional routes", () => {
  expect(isProjectOptionalRoute(paths.project({ orgId, projectId }))).toBe(false);
  expect(isProjectOptionalRoute(paths.uploadCenter({ orgId, projectId }))).toBe(false);
  expect(isProjectOptionalRoute("")).toBe(false);
  expect(isProjectOptionalRoute(null)).toBe(false);
  expect(isProjectOptionalRoute(undefined)).toBe(false);
});
