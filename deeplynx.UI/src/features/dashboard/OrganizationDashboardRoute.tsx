// The org dashboard, at `organizations/:orgId` (see routeTable.tsx). Scoped
// by the :orgId URL segment rather than the org cookie: the parent
// `organization` route's loader has already validated that segment and
// redirected to /select-org if it was missing or unparseable, so there's
// nothing left to check here.
import { useLoaderData, type LoaderFunction } from "react-router-dom";
import HomeDashboardClient from "@/features/dashboard/HomeDashboardClient";
import { mapToProjectResponseDtos } from "@/shared/types/dtoMappers";
import { ProjectResponseDto } from "@/shared/types/responseDTOs";
import { getAllProjects } from "@/shared/api/projectsServices";

type LoaderData = { projects: ProjectResponseDto[] };

export const organizationDashboardLoader: LoaderFunction = async ({ params }) => {
  const organizationId = Number(params.orgId);

  let projects: ProjectResponseDto[] = [];
  try {
    const { items } = await getAllProjects(organizationId, true);
    projects = items.map(mapToProjectResponseDtos);
  } catch (e) {
    console.error("getAllProjects failed:", e);
  }

  return { projects } satisfies LoaderData;
};

export default function OrganizationDashboardRoute() {
  const { projects } = useLoaderData() as LoaderData;
  return <HomeDashboardClient initialProjects={projects} />;
}
