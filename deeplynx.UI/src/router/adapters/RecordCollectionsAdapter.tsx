// page.tsx today: gets {organizationId, projectId} via
// getRecordCollectionsRouteContext(), fetches the first page of record
// collections, renders <RecordCollectionsClient organizationId projectId initialRecordCollectionsPage />.
import { useLoaderData, type LoaderFunction } from "react-router-dom";
import RecordCollectionsClient from "@/app/(home)/record_collections/RecordCollectionsClient";
import { COLLECTIONS_DASHBOARD_PER_PAGE } from "@/app/(home)/record_collections/components/recordCollections.constants";
import { PaginatedRecordCollectionsResponseDto } from "@/app/(home)/types/responseDTOs";
import { getAllRecordCollections } from "@/app/lib/client_service/record_collection_services.client";
import { requireRecordCollectionsContext } from "@/router/session";

type LoaderData = {
  organizationId: number;
  projectId: number;
  initialRecordCollectionsPage: PaginatedRecordCollectionsResponseDto;
};

export const recordCollectionsLoader: LoaderFunction = async () => {
  const { organizationId, projectId } = requireRecordCollectionsContext();
  const initialRecordCollectionsPage = await getAllRecordCollections(organizationId, projectId, {
    pageNumber: 1,
    pageSize: COLLECTIONS_DASHBOARD_PER_PAGE,
    sort: "updatedDesc",
  });

  return { organizationId, projectId, initialRecordCollectionsPage } satisfies LoaderData;
};

export default function RecordCollectionsAdapter() {
  const data = useLoaderData() as LoaderData;
  return (
    <RecordCollectionsClient
      organizationId={data.organizationId}
      projectId={data.projectId}
      initialRecordCollectionsPage={data.initialRecordCollectionsPage}
    />
  );
}
