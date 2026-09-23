// page.tsx today: notFound() if no :id; reads organizationId from the org
// cookie (redirect /select-org if missing/unparseable); fetches
// getAllProjectsServer and finds the matching project, notFound() if absent;
// renders <ProjectDetailClient initialProject projectId />.
import { redirect, useLoaderData, type LoaderFunction } from "react-router-dom";
import ProjectDetailClient from "@/app/(home)/project/[id]/ProjectDetailClient";
import { mapToProjectResponseDtos } from "@/app/(home)/dtoMappers";
import { ProjectResponseDto } from "@/app/(home)/types/responseDTOs";
import { getAllProjects } from "@/app/lib/client_service/projects_services.client";
import { readOrganizationId } from "@/router/session";
import NotFound from "@/router/NotFound";

type LoaderData =
  | { notFound: true }
  | { notFound: false; initialProject: ProjectResponseDto; projectId: string };

export const projectDetailLoader: LoaderFunction = async ({ params }) => {
  const id = params.id;
  if (!id) return { notFound: true } satisfies LoaderData;

  const organizationId = readOrganizationId();
  if (organizationId == null) {
    throw redirect("/select-org");
  }

  const { items } = await getAllProjects(organizationId, true);
  const initialProjects = items.map(mapToProjectResponseDtos);
  const initialProject = initialProjects.find((p) => p.id === id);

  if (!initialProject) return { notFound: true } satisfies LoaderData;
  return { notFound: false, initialProject, projectId: id } satisfies LoaderData;
};

export default function ProjectDetailAdapter() {
  const data = useLoaderData() as LoaderData;
  if (data.notFound) return <NotFound />;
  return <ProjectDetailClient initialProject={data.initialProject} projectId={data.projectId} />;
}
