// page.tsx today: gets {organizationId, projectId} via
// getRecordCollectionsRouteContext(); renders
// <NewCollectionClient organizationId projectId />.
import { useLoaderData, type LoaderFunction } from "react-router-dom";
import NewCollectionClient from "@/features/record-collections/new-collection/NewCollectionClient";
import { requireRecordCollectionsContext } from "@/core/router/session";

type LoaderData = { organizationId: number; projectId: number };

export const newCollectionLoader: LoaderFunction = async () => {
  return requireRecordCollectionsContext() satisfies LoaderData;
};

export default function NewCollectionAdapter() {
  const { organizationId, projectId } = useLoaderData() as LoaderData;
  return <NewCollectionClient organizationId={organizationId} projectId={projectId} />;
}
