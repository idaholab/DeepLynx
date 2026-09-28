// page.tsx today: reads organizationId from the org cookie, redirects to
// /select-org if missing/unparseable, fetches getAllProjectsServer, and
// renders <HomeDashboardClient initialProjects={projects} />.
import { redirect, useLoaderData, type LoaderFunction } from "react-router-dom";
import HomeDashboardClient from "@/features/dashboard/HomeDashboardClient";
import { mapToProjectResponseDtos } from "@/shared/types/dtoMappers";
import { ProjectResponseDto } from "@/shared/types/responseDTOs";
import { getAllProjects } from "@/shared/api/projectsServices";
import { readOrganizationId } from "@/core/router/session";

type LoaderData = { projects: ProjectResponseDto[] };

export const homeLoader: LoaderFunction = async () => {
  const organizationId = readOrganizationId();
  if (organizationId == null) {
    throw redirect("/select-org");
  }

  let projects: ProjectResponseDto[] = [];
  try {
    const { items } = await getAllProjects(organizationId, true);
    projects = items.map(mapToProjectResponseDtos);
  } catch (e) {
    console.error("getAllProjects failed:", e);
  }

  return { projects } satisfies LoaderData;
};

export default function HomeAdapter() {
  const { projects } = useLoaderData() as LoaderData;
  return <HomeDashboardClient initialProjects={projects} />;
}
