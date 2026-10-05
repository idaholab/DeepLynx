// page.tsx today: gets {organizationId, projectId} via
// getRecordCollectionsRouteContext(); renders
// <NewCollectionClient organizationId projectId />.
import { useLoaderData, type LoaderFunction } from "react-router-dom";
import NewCollectionClient from "@/features/record-collections/new-collection/NewCollectionClient";

type LoaderData = { organizationId: number; projectId: number };

export const newCollectionLoader: LoaderFunction = async ({ params }) => {
  return {
    organizationId: Number(params.orgId),
    projectId: Number(params.projectId),
  } satisfies LoaderData;
};

export default function NewCollectionRoute() {
  const { organizationId, projectId } = useLoaderData() as LoaderData;
  return <NewCollectionClient organizationId={organizationId} projectId={projectId} />;
}
