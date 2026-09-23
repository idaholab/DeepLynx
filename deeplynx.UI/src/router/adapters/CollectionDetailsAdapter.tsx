// page.tsx today: notFound() if :collectionId isn't a finite number; gets
// {organizationId, projectId} via getRecordCollectionsRouteContext();
// fetches the collection by id (notFound() if absent) and its records;
// renders <CollectionDetailsClient organizationId projectId initialCollection initialCollectionRecords />.
import { useLoaderData, type LoaderFunction } from "react-router-dom";
import CollectionDetailsClient from "@/app/(home)/record_collections/[collectionId]/CollectionDetailsClient";
import { RecordCollectionResponseDto, RecordResponseDto } from "@/app/(home)/types/responseDTOs";
import {
  getRecordCollectionById,
  getRecordsInRecordCollection,
} from "@/app/lib/client_service/record_collection_services.client";
import { requireRecordCollectionsContext } from "@/router/session";
import NotFound from "@/router/NotFound";

type LoaderData =
  | { notFound: true }
  | {
      notFound: false;
      organizationId: number;
      projectId: number;
      initialCollection: RecordCollectionResponseDto;
      initialCollectionRecords: RecordResponseDto[];
    };

export const collectionDetailsLoader: LoaderFunction = async ({ params }) => {
  const parsedCollectionId = Number(params.collectionId);
  if (!Number.isFinite(parsedCollectionId)) {
    return { notFound: true } satisfies LoaderData;
  }

  const { organizationId, projectId } = requireRecordCollectionsContext();
  const initialCollection = await getRecordCollectionById(organizationId, projectId, parsedCollectionId);

  if (!initialCollection) {
    return { notFound: true } satisfies LoaderData;
  }

  const { items: initialCollectionRecords } = await getRecordsInRecordCollection(
    organizationId,
    projectId,
    parsedCollectionId,
  );

  return {
    notFound: false,
    organizationId,
    projectId,
    initialCollection,
    initialCollectionRecords,
  } satisfies LoaderData;
};

export default function CollectionDetailsAdapter() {
  const data = useLoaderData() as LoaderData;
  if (data.notFound) return <NotFound />;
  return (
    <CollectionDetailsClient
      organizationId={data.organizationId}
      projectId={data.projectId}
      initialCollection={data.initialCollection}
      initialCollectionRecords={data.initialCollectionRecords}
    />
  );
}
