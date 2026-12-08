// page.tsx today: reads fromProject/search from searchParams, organizationId
// from the org cookie (falls back to auth() session, unreachable client-side
// in practice — see DataSchemaRoute), fetches getAllProjectsServer, and
// renders <AllRecordsClient initialProjects initialSelectedProjects initialSearchTerm />.
import { useState } from "react";
import {
  useLoaderData,
  useLocation,
  useNavigationType,
  type LoaderFunction,
} from "react-router-dom";
import AllRecordsClient from "@/features/data-catalog/all-records/AllRecordsClient";
import { getAllProjects } from "@/shared/api/projectsServices";

type LoaderData = {
  initialProjects: { id: string; name: string }[];
  initialSelectedProjects: string[];
  initialSearchTerm: string;
};

export const allRecordsLoader: LoaderFunction = async ({ request, params }) => {
  const searchParams = new URL(request.url).searchParams;
  const fromProject = searchParams.get("fromProject") ?? "";
  const initialSearchTerm = searchParams.get("search") ?? "";

  const organizationId = Number(params.orgId);
  const { items: projects } = await getAllProjects(organizationId);
  const initialProjects = projects.map((p) => ({ id: String(p.id), name: p.name }));
  const initialSelectedProjects = fromProject ? [fromProject] : [];

  return { initialProjects, initialSelectedProjects, initialSearchTerm } satisfies LoaderData;
};

export default function AllRecordsRoute() {
  const { initialProjects, initialSelectedProjects, initialSearchTerm } =
    useLoaderData() as LoaderData;

  // One client instance per history entry, so moving between two Search
  // entries (re-clicking the sidebar link, then Back) remounts and restores
  // that entry's snapshot. A REPLACE (e.g. dropping ?search= from the URL)
  // stays on the same instance: it rewrites the current entry, it isn't a new one.
  const location = useLocation();
  const navigationType = useNavigationType();
  const [instanceKey, setInstanceKey] = useState(location.key);
  const [lastLocationKey, setLastLocationKey] = useState(location.key);
  if (location.key !== lastLocationKey) {
    setLastLocationKey(location.key);
    if (navigationType !== "REPLACE") setInstanceKey(location.key);
  }

  return (
    <AllRecordsClient
      key={instanceKey}
      initialProjects={initialProjects}
      initialSelectedProjects={initialSelectedProjects}
      initialSearchTerm={initialSearchTerm}
    />
  );
}
