// page.tsx today: reads fromProject/search from searchParams, organizationId
// from the org cookie (falls back to auth() session, unreachable client-side
// in practice — see DataSchemaAdapter), fetches getAllProjectsServer, and
// renders <AllRecordsClient initialProjects initialSelectedProjects initialSearchTerm />.
import { useLoaderData, type LoaderFunction } from "react-router-dom";
import AllRecordsClient from "@/app/(home)/data_catalog/all_records/AllRecordsClient";
import { getAllProjects } from "@/app/lib/client_service/projects_services.client";
import { readOrganizationId } from "@/router/session";

type LoaderData = {
  initialProjects: { id: string; name: string }[];
  initialSelectedProjects: string[];
  initialSearchTerm: string;
};

export const allRecordsLoader: LoaderFunction = async ({ request }) => {
  const params = new URL(request.url).searchParams;
  const fromProject = params.get("fromProject") ?? "";
  const initialSearchTerm = params.get("search") ?? "";

  const organizationId = readOrganizationId();
  const { items: projects } = await getAllProjects(organizationId as number);
  const initialProjects = projects.map((p) => ({ id: String(p.id), name: p.name }));
  const initialSelectedProjects = fromProject ? [fromProject] : [];

  return { initialProjects, initialSelectedProjects, initialSearchTerm } satisfies LoaderData;
};

export default function AllRecordsAdapter() {
  const { initialProjects, initialSelectedProjects, initialSearchTerm } =
    useLoaderData() as LoaderData;
  return (
    <AllRecordsClient
      initialProjects={initialProjects}
      initialSelectedProjects={initialSelectedProjects}
      initialSearchTerm={initialSearchTerm}
    />
  );
}
