// src/core/router/projectOptionalRoutes.ts
//
// Org-level pages that work with or without a selected project. On these
// routes the URL carries no :projectId, but leaving a project to visit one of
// them must not deselect it: the sidebar keeps showing that project's pages so
// the user can navigate straight back, instead of returning to the org
// dashboard to pick the project again. Reaching them with no project selected
// (e.g. from the org dashboard) still gives the plain org-level view.
import { matchPath } from "react-router-dom";
import { PATTERNS } from "@/core/router/paths";

const PROJECT_OPTIONAL_PATTERNS: readonly string[] = [PATTERNS.allRecords, PATTERNS.queryBuilder];

/** True when `pathname` is an org-level page that keeps the selected project. */
export function isProjectOptionalRoute(pathname: string | null | undefined): boolean {
  if (!pathname) return false;
  return PROJECT_OPTIONAL_PATTERNS.some((pattern) => matchPath(pattern, pathname) !== null);
}
