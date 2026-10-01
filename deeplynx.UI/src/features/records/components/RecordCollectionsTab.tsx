"use client";

import { PaginatedRecordCollectionsResponseDto } from "@/shared/types/responseDTOs";
import { useLanguage } from "@/core/providers/Language";
import { getRecordCollectionsForRecord } from "@/shared/api/recordCollectionServices";
import { useEffect, useState } from "react";
import PaginationControls from "@/shared/components/PaginationControls";
import CollectionDashboardCard from "@/shared/components/CollectionDashboardCard";
import { useToast } from "@/core/providers/ToastProvider";
import { paths } from "@/core/router/paths";

interface Props {
  organizationId: number;
  projectId: number;
  recordId: number;
}

export default function RecordCollectionsTab({
  organizationId,
  projectId,
  recordId,
}: Props) {
  const { t } = useLanguage();

  const [pageNumber, setPageNumber] = useState(1);
  const [pageSize, setPageSize] = useState(10);
  const { showToast } = useToast();
  const [pageData, setPageData] =
    useState<PaginatedRecordCollectionsResponseDto | null>(null);
  const collections = pageData?.items ?? [];
  const [isLoadingCollections, setIsLoadingCollections] = useState(true);
  const [collectionError, setCollectionError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;

    const fetchCollections = async () => {
      setIsLoadingCollections(true);
      setCollectionError(null);

      try {
        const result = await getRecordCollectionsForRecord(
          organizationId,
          projectId,
          recordId,
          { pageNumber, pageSize },
        );
        if (cancelled) return;
        setPageData(result);
      } catch (error) {
        if (cancelled) return;
        console.error("Error fetching record collections:", error);
        setPageData(null);
        setCollectionError(t.translations.FAILED_TO_LOAD_RECORD_COLLECTIONS);
        showToast("error", t.translations.FAILED_TO_LOAD_RECORD_COLLECTIONS);
      } finally {
        if (!cancelled) setIsLoadingCollections(false);
      }
    };

    fetchCollections();

    return () => {
      cancelled = true;
    };
  }, [
    organizationId,
    projectId,
    recordId,
    pageNumber,
    pageSize,
    t.translations.FAILED_TO_LOAD_RECORD_COLLECTIONS,
  ]);

  useEffect(() => {
    setPageNumber(1);
  }, [organizationId, projectId, recordId]);

  if (isLoadingCollections) {
    return (
      <div className="card mt-4 border border-base-300/50 bg-base-100 shadow-sm">
        <div className="card-body">
          <div className="flex items-center gap-3">
            <span className="loading loading-spinner loading-md" />
            <p>{t.translations.LOADING_RECORD_COLLECTIONS}</p>
          </div>
        </div>
      </div>
    );
  }

  if (collectionError) {
    return (
      <div className="mt-4 alert alert-error">
        <span>{collectionError}</span>
      </div>
    );
  }

  if (collections.length === 0) {
    return (
      <div className="card mt-4 border border-base-300/50 bg-base-100 shadow-sm">
        <div className="card-body">
          <h3 className="card-title">{t.translations.RECORD_COLLECTIONS}</h3>
          <p className="opacity-80">
            {t.translations.RECORD_NOT_IN_ANY_COLLECTIONS}
          </p>
        </div>
      </div>
    );
  }

  return (
    <div className="mt-4 space-y-4 p-2">
      <div className="grid gap-4">
        {collections.map((collection) => (
          <CollectionDashboardCard
            key={collection.id}
            collection={collection}
            detailsHref={`${paths.recordCollection({ orgId: organizationId, projectId, collectionId: collection.id })}?returnTo=${encodeURIComponent(paths.record({ orgId: organizationId, projectId, recordId }))}`}
            showBadges={false}
          />
        ))}
      </div>

      {pageData && pageData.totalPages > 1 ? (
        <PaginationControls
          currentPage={pageData.pageNumber}
          pageSize={pageData.pageSize}
          totalPages={pageData.totalPages}
          onPageChange={setPageNumber}
          onPageSizeChange={(nextPageSize) => {
            setPageSize(nextPageSize);
            setPageNumber(1);
          }}
        />
      ) : null}
    </div>
  );
}
