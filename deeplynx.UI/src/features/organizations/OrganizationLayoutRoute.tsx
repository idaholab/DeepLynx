// src/features/organizations/OrganizationLayoutRoute.tsx
//
// Loader for the `/organizations/:orgId` parent route (see routes.tsx and
// core/router/layouts.tsx's `OrganizationLayout`). Does cheap, synchronous
// validation of the :orgId segment only — it does not fetch the
// organization itself (OrganizationSessionProvider does that once it picks
// up the id via useParams(), see core/providers/OrganizationSessionProvider.tsx).
import { redirect, type LoaderFunction } from "react-router-dom";

export const organizationLayoutLoader: LoaderFunction = ({ params }) => {
  const orgId = Number(params.orgId);
  if (!Number.isFinite(orgId)) {
    throw redirect("/select-org");
  }
  return null;
};
