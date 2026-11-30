// page.tsx today: notFound() if no :id; reads organizationId from the org
// cookie (redirect /select-org if missing/unparseable); fetches
// getAllProjectsServer, notFound() if no matching project; renders
// <ProjectSettingsClient projects initialProject />.
import { useLoaderData, type LoaderFunction } from "react-router-dom";
import ProjectSettingsClient from "@/features/projects/detail/project-settings/ProjectSettingsClient";
import { mapToProjectResponseDtos } from "@/shared/types/dtoMappers";
import { ProjectResponseDto } from "@/shared/types/responseDTOs";
import { getAllProjects } from "@/shared/api/projectsServices";
import NotFound from "@/core/router/NotFound";

type LoaderData =
  | { notFound: true }
  | { notFound: false; projects: ProjectResponseDto[]; initialProject: ProjectResponseDto };

export const projectSettingsLoader: LoaderFunction = async ({ params }) => {
  const projectId = params.projectId;
  const organizationId = Number(params.orgId);

  const { items } = await getAllProjects(organizationId);
  const projects = items.map(mapToProjectResponseDtos);
  const initialProject = projects.find((p) => p.id == projectId);

  if (initialProject === undefined) return { notFound: true } satisfies LoaderData;
  return { notFound: false, projects, initialProject } satisfies LoaderData;
};

export default function ProjectSettingsRoute() {
  const data = useLoaderData() as LoaderData;
  if (data.notFound) return <NotFound />;
  return <ProjectSettingsClient projects={data.projects} initialProject={data.initialProject} />;
}
