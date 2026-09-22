// page.tsx today: notFound() if no :id; reads organizationId from the org
// cookie (redirect /select-org if missing/unparseable); fetches
// getAllProjectsServer, notFound() if no matching project; renders
// <ProjectSettingsClient projects initialProject />.
import { redirect, useLoaderData, type LoaderFunction } from "react-router-dom";
import ProjectSettingsClient from "@/app/(home)/project/[id]/project_settings/ProjectSettingsClient";
import { mapToProjectResponseDtos } from "@/app/(home)/dtoMappers";
import { ProjectResponseDto } from "@/app/(home)/types/responseDTOs";
import { getAllProjects } from "@/app/lib/client_service/projects_services.client";
import { readOrganizationId } from "@/router/session";
import NotFound from "@/router/NotFound";

type LoaderData =
  | { notFound: true }
  | { notFound: false; projects: ProjectResponseDto[]; initialProject: ProjectResponseDto };

export const projectSettingsLoader: LoaderFunction = async ({ params }) => {
  const id = params.id;
  if (!id) return { notFound: true } satisfies LoaderData;

  const organizationId = readOrganizationId();
  if (organizationId == null) {
    throw redirect("/select-org");
  }

  const { items } = await getAllProjects(organizationId as number);
  const projects = items.map(mapToProjectResponseDtos);
  const initialProject = projects.find((p) => p.id == id);

  if (initialProject === undefined) return { notFound: true } satisfies LoaderData;
  return { notFound: false, projects, initialProject } satisfies LoaderData;
};

export default function ProjectSettingsAdapter() {
  const data = useLoaderData() as LoaderData;
  if (data.notFound) return <NotFound />;
  return <ProjectSettingsClient projects={data.projects} initialProject={data.initialProject} />;
}
