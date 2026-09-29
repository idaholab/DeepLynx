"use client";

import PaginationControls, {
  DEFAULT_PAGE_SIZE_OPTIONS,
} from "@/shared/components/PaginationControls";
import SearchInput from "@/shared/components/SearchInput";
import { useLanguage } from "@/core/providers/Language";
import Link from "next/link";
import { PaginatedRecordCollectionsResponseDto } from "@/shared/types/responseDTOs";
import CollectionDashboardCard from "@/shared/components/CollectionDashboardCard";
import CollectionSortControl from "./components/CollectionSortControl";
import FilterSidebar from "./components/FilterSidebar";
import SectionCard from "./components/SectionCard";
import { COLLECTION_BADGE_DISPLAY_LIMIT } from "./components/recordCollections.constants";
import { useCollectionsDashboard } from "./hooks/useCollectionsDashboard";
import { getSensitivityClass } from "@/features/record-collections/lib/record_helpers";
import {
  newRecordCollectionPath,
  recordCollectionPath,
  recordCollectionsPath,
} from "@/core/router/paths";

type Props = {
  organizationId: number;
  projectId: number;
  initialRecordCollectionsPage: PaginatedRecordCollectionsResponseDto;
};

export default function RecordCollectionsClient({
  organizationId,
  projectId,
  initialRecordCollectionsPage,
}: Props) {
  const { t } = useLanguage();

  const {
    summary,
    searchInput,
    sortControl,
    filterSidebar,
    collectionCards,
    pagination,
  } = useCollectionsDashboard({
    organizationId,
    projectId,
    initialPage: initialRecordCollectionsPage,
  });

  return (
    <main className="min-h-screen bg-base-200/30">
      <section className="border-b border-base-300/50 bg-base-100">
        <div className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-3 py-5 sm:px-6 lg:px-8">
          <div className="flex flex-col gap-3 lg:flex-row lg:items-end lg:justify-between">
            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-base-content/60">
                {t.translations.RECORD_COLLECTIONS}
              </p>
              <h1 className="text-2xl font-bold text-base-content sm:text-3xl">
                {t.translations.RECORD_COLLECTIONS_COLLECTION_DASHBOARD}
              </h1>
              <p className="mt-3 max-w-3xl text-base-content/70">
                {t.translations.RECORD_COLLECTIONS_BROWSE_CREATE_MODIFY_EXISTING}
              </p>
            </div>
          </div>
        </div>
      </section>

      <section className="mx-auto w-full max-w-7xl px-3 py-5 sm:px-6 lg:px-8">
        <div className="space-y-6">
          <div className="grid gap-4 lg:grid-cols-[320px_minmax(0,1fr)] lg:items-start">
            <div className="lg:sticky lg:top-4">
              <FilterSidebar {...filterSidebar} />
            </div>

            <SectionCard
              title={t.translations.RECORD_COLLECTIONS_ALL}
              subtitle={
                t.translations.RECORD_COLLECTIONS_BROWSE_SEARCH_OPEN_PROJECT
              }
              action={
                <div className="flex flex-wrap items-center justify-end gap-3">
                  <div className="rounded-lg border border-base-300/50 bg-base-100 px-3 py-2 text-sm">
                    <span className="text-base-content/70">
                      {t.translations.RECORD_COLLECTIONS_TOTAL_COLLECTIONS}{" "}
                    </span>
                    <span className="font-semibold text-base-content">
                      {summary.filteredCount}
                    </span>
                  </div>
                  <Link
                    href={newRecordCollectionPath(organizationId, projectId)}
                    className="btn btn-primary px-2 text-primary-content"
                  >
                    {t.translations.RECORD_COLLECTIONS_NEW}
                  </Link>
                </div>
              }
            >
              <div className="grid gap-3 lg:grid-cols-[minmax(0,1fr)_18rem]">
                <SearchInput
                  className="self-end"
                  placeholder={
                    t.translations
                      .RECORD_COLLECTIONS_FILTER_BY_TITLE_OR_DESCRIPTION
                  }
                  {...searchInput}
                />
                <CollectionSortControl {...sortControl} />
              </div>

              <div
                className={`grid gap-4 transition-opacity ${
                  summary.isLoading ? "opacity-70" : "opacity-100"
                }`}
              >
                {collectionCards.items.map((collection) => {
                  const labelsExpanded = collectionCards.isLabelsExpanded(
                    collection.id,
                  );
                  const tagsExpanded = collectionCards.isTagsExpanded(
                    collection.id,
                  );
                  return (
                    <CollectionDashboardCard
                      key={collection.id}
                      collection={collection}
                      labelsExpanded={labelsExpanded}
                      tagsExpanded={tagsExpanded}
                      badgeDisplayLimit={COLLECTION_BADGE_DISPLAY_LIMIT}
                      getSensitivityClass={getSensitivityClass}
                      onToggleLabels={collectionCards.onToggleLabels}
                      onToggleTags={collectionCards.onToggleTags}
                      detailsHref={`${recordCollectionPath(organizationId, projectId, collection.id)}?returnTo=${encodeURIComponent(recordCollectionsPath(organizationId, projectId))}`}
                    />
                  );
                })}

                {!collectionCards.items.length ? (
                  <div className="rounded-xl border border-dashed border-base-300/50 bg-base-100 px-4 py-8 text-center text-sm text-base-content/70">
                    {summary.isLoading
                      ? t.translations.LOADING
                      : t.translations
                          .RECORD_COLLECTIONS_NO_RECORDS_MATCH_SEARCH}
                  </div>
                ) : null}
              </div>

              {pagination.totalItems > pagination.pageSize ? (
                <div className="flex flex-col gap-3 border-t border-base-200 pt-4 sm:items-center sm:justify-between">
                  <span className="text-sm text-base-content/70">
                    {`${t.translations.SHOWING} ${pagination.startIndex + 1}-${Math.min(
                      pagination.startIndex + pagination.pageSize,
                      pagination.totalItems,
                    )} ${t.translations.OF} ${pagination.totalItems}`}
                  </span>
                  <PaginationControls
                    currentPage={pagination.currentPage}
                    pageSize={pagination.pageSize}
                    totalPages={pagination.totalPages}
                    pageSizeOptions={DEFAULT_PAGE_SIZE_OPTIONS}
                    onPageChange={pagination.onPageChange}
                    onPageSizeChange={pagination.onPageSizeChange}
                  />
                </div>
              ) : null}
            </SectionCard>
          </div>
        </div>
      </section>
    </main>
  );
}
