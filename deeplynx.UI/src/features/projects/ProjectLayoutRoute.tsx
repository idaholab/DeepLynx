// src/features/projects/ProjectLayoutRoute.tsx
//
// Loader for the `organizations/:orgId/projects/:projectId` parent route
// (see routeTable.ts). Does cheap, synchronous validation of the
// :projectId segment only — it does not fetch the project itself
// (ProjectSessionProvider does that once it picks up the id via
// useParams(), see core/providers/ProjectSessionProvider.tsx).
import { redirect, type LoaderFunction } from "react-router-dom";
import { paths } from "@/core/router/paths";

export const projectLayoutLoader: LoaderFunction = ({ params }) => {
  const projectId = Number(params.projectId);
  if (!Number.isFinite(projectId)) {
    // Org context is already known-good by the time this loader runs
    // (it's nested inside the organizations/:orgId branch) — back out one
    // level rather than all the way to /select-org.
    throw redirect(paths.organization({ orgId: params.orgId ?? "" }));
  }
  return null;
};
