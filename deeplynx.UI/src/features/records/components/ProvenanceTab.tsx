"use client";

import { useLanguage } from "@/core/providers/Language";
import RecordHistorySnapshotComparison from "./RecordHistorySnapshotComparison";
import RecordProvenanceTimeline from "./RecordProvenanceTimeline";
import { useRecordProvenanceHistory } from "../hooks/useRecordProvenanceHistory";

interface Props {
  organizationId: number;
  projectId: number;
  recordId: number;
}

// Deterministic height of the right column with a comparison active.
const RIGHT_COLUMN_HEIGHT_PX = 714;

export default function ProvenanceTab({
  organizationId,
  projectId,
  recordId,
}: Props) {
  const { t } = useLanguage();
  const history = useRecordProvenanceHistory(organizationId, projectId, recordId);

  if (history.isLoading) {
    return (
      <div className="card mt-4 border border-base-300/50 bg-base-100 shadow-sm">
        <div className="card-body">
          <div className="flex items-center gap-3">
            <span className="loading loading-spinner loading-md" />
            <p>{t.translations.LOADING_RECORD_HISTORY}</p>
          </div>
        </div>
      </div>
    );
  }

  if (history.notFoundError) {
    return (
      <div className="card mt-4 border border-base-300/50 bg-base-100 shadow-sm">
        <div className="card-body">
          <h3 className="card-title">{t.translations.NOT_FOUND}</h3>
          <p className="opacity-80">{history.notFoundError}</p>
        </div>
      </div>
    );
  }

  if (history.loadError) {
    return (
      <div className="mt-4 alert alert-error">
        <span>{history.loadError}</span>
        <button
          className="btn btn-sm btn-outline ml-auto"
          onClick={history.retry}
        >
          {t.translations.RETRY}
        </button>
      </div>
    );
  }

  if (history.records.length === 0) {
    return (
      <div className="card mt-4 border border-base-300/50 bg-base-100 shadow-sm">
        <div className="card-body">
          <h3 className="card-title">{t.translations.PROVENANCE}</h3>
          <p className="opacity-80">
            {history.emptyMessage}
          </p>
        </div>
      </div>
    );
  }

  return (
    <div className="mt-4 grid grid-cols-1 xl:grid-cols-3 gap-4 items-start">
      <RecordProvenanceTimeline
        records={history.records}
        recordSummaries={history.recordSummaries}
        primaryIndex={history.primaryIndex}
        comparisonIndex={history.comparisonIndex}
        onRowClick={history.handleRowClick}
        isComparisonActive={history.isComparisonActive}
        changedCount={history.changedCount}
        placeholderValue={history.placeholderValue}
        maxHeight={RIGHT_COLUMN_HEIGHT_PX}
      />
      <div className="xl:col-span-2">
        <RecordHistorySnapshotComparison
          primaryIndex={history.primaryIndex}
          comparisonIndex={history.comparisonIndex}
          selectedMap={history.selectedMap}
          comparisonMap={history.comparisonMap}
          showOnlyChanges={history.showOnlyChanges}
          setShowOnlyChanges={history.setShowOnlyChanges}
          isUiPending={history.isUiPending}
          visibleRows={history.visibleRows}
          expandedRows={history.expandedRows}
          toggleExpand={history.toggleExpand}
          hasMoreRows={history.hasMoreRows}
          onLoadMore={history.onLoadMore}
          totalRowCount={history.flatRows.length}
          classInfoMap={history.classInfoMap}
          isLoadingClasses={history.isLoadingClasses}
          isLoadingSnapshot={history.isLoadingSelectedSnapshot}
          isLoadingComparisonSnapshot={history.isLoadingComparisonSnapshot}
          placeholderValue={history.placeholderValue}
        />
      </div>
    </div>
  );
}