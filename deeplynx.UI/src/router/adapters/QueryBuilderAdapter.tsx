// page.tsx today: reads fromProject/projectIds/search/savedSearchId from
// searchParams, organizationId from the org cookie, fetches
// getAllProjectsServer, and renders <QueryBuilderClient ... organizationId savedSearchId />.
import { useLoaderData, type LoaderFunction } from "react-router-dom";
import QueryBuilderClient from "@/app/(home)/data_catalog/query_builder/QueryBuilderClient";
import { getAllProjects } from "@/app/lib/client_service/projects_services.client";
import { readOrganizationId } from "@/router/session";

type LoaderData = {
  initialProjects: { id: string; name: string }[];
  initialSelectedProjects: string[];
  initialSearchTerm: string;
  organizationId: number;
  savedSearchId?: number;
};

export const queryBuilderLoader: LoaderFunction = async ({ request }) => {
  const params = new URL(request.url).searchParams;
  const fromProject = params.get("fromProject") ?? "";
  const projectIdsFromWidget = params.getAll("projectIds");
  const initialSearchTerm = params.get("search") ?? "";
  const savedSearchIdParam = params.get("savedSearchId");
  const savedSearchId = savedSearchIdParam ? Number(savedSearchIdParam) : undefined;

  const organizationId = readOrganizationId() as number;
  const { items: projects } = await getAllProjects(organizationId);
  const initialProjects = projects.map((p) => ({ id: String(p.id), name: p.name }));
  const initialSelectedProjects =
    projectIdsFromWidget.length > 0
      ? projectIdsFromWidget
      : fromProject
        ? [fromProject]
        : [];

  return {
    initialProjects,
    initialSelectedProjects,
    initialSearchTerm,
    organizationId,
    savedSearchId,
  } satisfies LoaderData;
};

export default function QueryBuilderAdapter() {
  const { initialProjects, initialSelectedProjects, initialSearchTerm, organizationId, savedSearchId } =
    useLoaderData() as LoaderData;
  return (
    <QueryBuilderClient
      initialProjects={initialProjects}
      initialSelectedProjects={initialSelectedProjects}
      initialSearchTerm={initialSearchTerm}
      organizationId={organizationId}
      savedSearchId={savedSearchId}
    />
  );
}
