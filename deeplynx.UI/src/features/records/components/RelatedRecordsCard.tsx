// src/features/records/components/RelatedRecordsCard.tsx

"use client";

import { useLanguage } from "@/core/providers/Language";
import { useLocalPagination } from "@/shared/hooks/useLocalPagination";
import { PlusIcon } from "@heroicons/react/24/outline";
import React, { useEffect, useRef } from "react";
import PaginationControls from "@/shared/components/PaginationControls";

export interface CardColumn<T extends object> {
  key: keyof T;
  label: string;
  render?: (row: T) => React.ReactNode;
}

interface RelatedRecordsCardProps<T extends object> {
  title?: string;
  columns: CardColumn<T>[];
  rows: T[];
  onLoadMore?: () => void;
  isLoading?: boolean;
  hasMore?: boolean;
  onAddRelationship?: () => void;
}

function RelatedRecordsCard<T extends object>({
  title,
  columns,
  rows,
  onLoadMore,
  isLoading = false,
  hasMore = false,
  onAddRelationship,
}: RelatedRecordsCardProps<T>) {
  const { t } = useLanguage();
  const scrollContainerRef = useRef<HTMLDivElement>(null);
  const cardTitle = title ?? `${t.translations.RELATIONSHIPS}:`;

    const {
    currentPage: relatedRecordPage,
    pageSize: relatedRecordPageSize,
    paginatedItems: paginatedRelatedRecord,
    resetPagination: resetRelatedRecordPagination,
    setCurrentPage: setRelatedRecordPage,
    setPageSize: setRelatedRecordPageSize,
    totalPages: relatedRecordTotalPages,
  } = useLocalPagination({
    items: rows,
    initialPageSize: 5,
  });

  useEffect(() => {
    resetRelatedRecordPagination();
  }, [rows, resetRelatedRecordPagination]);


  useEffect(() => {
    const scrollContainer = scrollContainerRef.current;
    if (!scrollContainer || !onLoadMore || !hasMore) return;

    const handleScroll = () => {
      if (isLoading) return;

      const { scrollTop, scrollHeight, clientHeight } = scrollContainer;
      if (scrollHeight - scrollTop <= clientHeight + 100) {
        onLoadMore();
      }
    };

    scrollContainer.addEventListener("scroll", handleScroll);
    return () => scrollContainer.removeEventListener("scroll", handleScroll);
  }, [onLoadMore, isLoading, hasMore]);

  return (
    <div className="card mt-4 border border-base-300/50 bg-base-100 p-2 shadow-sm">
      <div className="flex justify-between px-4">
        <h2 className="text-xl font-bold md-4 text-base-content break-all">
          {cardTitle}
        </h2>
        {onAddRelationship && (
          <button
            className="flex items-center justify-center rounded-full bg-primary text-white cursor-pointer"
            onClick={onAddRelationship}
          >
            <div className="flex pl-2 pr-2">{t.translations.ADD_EDGE} <PlusIcon className="size-6" /></div>
          </button>
        )}
      </div>
      <div className="card-body p-4">
        <div
          ref={scrollContainerRef}
          className="overflow-auto rounded-box border border-base-300/50 bg-base-100"
          style={{ maxHeight: "320px" }}
        >
          <table className="table">
            <thead className="sticky top-0 bg-base-200 z-10">
              <tr className="bg-base-200 text-base-content">
                {columns.map((col) => (
                  <th key={String(col.key)}>{col.label}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {paginatedRelatedRecord.map((row, i) => (
                <tr key={i}>
                  {columns.map((col) => {
                    const raw = row[col.key];
                    const content = col.render
                      ? col.render(row)
                      : (raw as React.ReactNode);
                    return <td key={String(col.key)}>{content}</td>;
                  })}
                </tr>
              ))}
              {/* Loading indicator row */}
              {isLoading && (
                <tr>
                  <td colSpan={columns.length} className="text-center py-4">
                    <span className="loading loading-spinner loading-sm"></span>
                    <span className="ml-2">{t.translations.LOADING}</span>
                  </td>
                </tr>
              )}
              {/* No more data indicator */}
              {!hasMore && rows.length > 0 && (
                <tr>
                  <td
                    colSpan={columns.length}
                    className="text-center py-2 text-base-content/50"
                  >
                    {t.translations.NO_MORE_RECORDS}
                  </td>
                </tr>
              )}
            </tbody>
          </table>
          {/* Empty state */}
          {rows.length === 0 && !isLoading && (
            <div className="text-center text-base-content/60 py-8">
              {t.translations.NO_RECORDS_FOUND}
            </div>
          )}
        </div>
        {/* Pagination Controls */}
        <div className="mt-2 flex justify-end">
          <PaginationControls
            currentPage={relatedRecordPage}
            pageSize={relatedRecordPageSize}
            totalPages={relatedRecordTotalPages}
            onPageChange={setRelatedRecordPage}
            onPageSizeChange={setRelatedRecordPageSize}
          />
        </div>
      </div>
    </div>
  );
}

export default RelatedRecordsCard;
