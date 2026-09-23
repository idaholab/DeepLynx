// page.tsx today: reads organizationId + projectId from cookies, fetches
// getAllProjectsServer, and renders <EventHistoryClient initialProjects initialSelectedProjects />
// wrapped in a <section>.
import { useLoaderData, type LoaderFunction } from "react-router-dom";
import EventHistoryClient from "@/app/(home)/event_management/EventHistoryClient";
import { getAllProjects } from "@/app/lib/client_service/projects_services.client";
import { readOrganizationId, readProjectId } from "@/router/session";

type LoaderData = {
  initialProjects: { id: string; name: string }[];
  initialSelectedProjects: string[];
};

export const eventManagementLoader: LoaderFunction = async () => {
  const organizationId = readOrganizationId() as number;
  const { items: projects } = await getAllProjects(organizationId);
  const initialProjects = projects.map((p) => ({ id: String(p.id), name: p.name }));

  const projectId = readProjectId();
  const initialSelectedProjects = projectId != null ? [String(projectId)] : [];

  return { initialProjects, initialSelectedProjects } satisfies LoaderData;
};

export default function EventManagementAdapter() {
  const { initialProjects, initialSelectedProjects } = useLoaderData() as LoaderData;
  return (
    <section>
      <EventHistoryClient
        initialProjects={initialProjects}
        initialSelectedProjects={initialSelectedProjects}
      />
    </section>
  );
}
