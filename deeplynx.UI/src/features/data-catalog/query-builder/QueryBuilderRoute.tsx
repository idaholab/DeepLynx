// page.tsx today: reads fromProject/projectIds/search/savedSearchId from
// searchParams, organizationId from the org cookie, fetches
// getAllProjectsServer, and renders <QueryBuilderClient ... organizationId savedSearchId />.
import { useLoaderData, type LoaderFunction } from "react-router-dom";
import QueryBuilderClient from "@/features/data-catalog/query-builder/QueryBuilderClient";
import { getAllProjects } from "@/shared/api/projectsServices";

type LoaderData = {
  initialProjects: { id: string; name: string }[];
  initialSelectedProjects: string[];
  initialSearchTerm: string;
  organizationId: number;
  savedSearchId?: number;
};

export const queryBuilderLoader: LoaderFunction = async ({ request, params }) => {
  const searchParams = new URL(request.url).searchParams;
  const fromProject = searchParams.get("fromProject") ?? "";
  const projectIdsFromWidget = searchParams.getAll("projectIds");
  const initialSearchTerm = searchParams.get("search") ?? "";
  const savedSearchIdParam = searchParams.get("savedSearchId");
  const savedSearchId = savedSearchIdParam ? Number(savedSearchIdParam) : undefined;

  const organizationId = Number(params.orgId);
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

export default function QueryBuilderRoute() {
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
