"use client";

import { useLanguage } from "@/core/providers/Language";
import { useMemo } from "react";
import RecordHistoryDifferenceTable from "./RecordHistoryDifferenceTable";
import { CompareMode, FlatDifferenceRow } from "./RecordHistoryDifferenceUtils";

interface ClassInfo {
  name: string;
  isArchived: boolean;
}

const COMPARE_MODE: CompareMode = "manual" as CompareMode;

// ---------------------------------------------------------------------------
// Small local replacement for RecordHistorySnapshotPropertiesCard.
// ---------------------------------------------------------------------------

function EntityFieldsCard({
  title,
  fields,
  placeholder,
}: {
  title: string;
  fields: Record<string, string> | null;
  placeholder: string;
}) {
  const entries = useMemo(
    () => (fields ? Object.entries(fields).sort((a, b) => a[0].localeCompare(b[0])) : []),
    [fields],
  );

  return (
    <div className="card border border-base-300/50 bg-base-100 shadow-sm">
      <div className="card-body p-3">
        <h4 className="card-title text-sm">{title}</h4>
        {entries.length === 0 ? (
          <p className="text-sm opacity-70">{placeholder}</p>
        ) : (
          <dl className="text-sm space-y-1">
            {entries.map(([key, value]) => (
              <div key={key} className="flex justify-between gap-3">
                <dt className="opacity-70 shrink-0">{key}</dt>
                <dd className="text-right break-all">{value || placeholder}</dd>
              </div>
            ))}
          </dl>
        )}
      </div>
    </div>
  );
}

interface Props {
  primaryIndex: number | null;
  comparisonIndex: number | null;
  selectedMap: Record<string, string>;
  comparisonMap: Record<string, string>;
  showOnlyChanges: boolean;
  setShowOnlyChanges: (checked: boolean) => void;
  isUiPending: boolean;
  visibleRows: FlatDifferenceRow[];
  expandedRows: Set<string>;
  toggleExpand: (id: string) => void;
  hasMoreRows: boolean;
  onLoadMore: () => void;
  totalRowCount: number;
  classInfoMap: Record<number, ClassInfo>;
  isLoadingClasses: boolean;
  placeholderValue: string;
}

export default function RecordHistorySnapshotComparison({
  primaryIndex,
  comparisonIndex,
  selectedMap,
  comparisonMap,
  showOnlyChanges,
  setShowOnlyChanges,
  isUiPending,
  visibleRows,
  expandedRows,
  toggleExpand,
  hasMoreRows,
  onLoadMore,
  totalRowCount,
  classInfoMap,
  isLoadingClasses,
  placeholderValue,
}: Props) {
  const { t } = useLanguage();

  return (
    <div className="xl:col-span-2 space-y-4">
      <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
        <EntityFieldsCard
          title={t.translations.RECORD_HISTORY_SELECTED_SNAPSHOT}
          fields={primaryIndex !== null ? selectedMap : null}
          placeholder={placeholderValue}
        />
        <EntityFieldsCard
          title={t.translations.RECORD_HISTORY_COMPARISON_SNAPSHOT}
          fields={comparisonIndex !== null ? comparisonMap : null}
          placeholder={placeholderValue}
        />
      </div>

      {isLoadingClasses ? (
        <div className="card border border-base-300/50 bg-base-100 shadow-sm">
          <div className="card-body">
            <div className="flex items-center gap-3">
              <span className="loading loading-spinner loading-sm" />
              <p className="text-sm opacity-70">{t.translations.LOADING}</p>
            </div>
          </div>
        </div>
      ) : (
        <RecordHistoryDifferenceTable
          compareMode={COMPARE_MODE}
          showOnlyChanges={showOnlyChanges}
          isUiPending={isUiPending}
          isLoadingSnapshot={false}
          isLoadingComparisonSnapshot={false}
          visibleRows={visibleRows}
          expandedRows={expandedRows}
          placeholderValue={placeholderValue}
          hasMoreRows={hasMoreRows}
          visibleRowCount={visibleRows.length}
          totalRowCount={totalRowCount}
          onShowOnlyChangesChange={setShowOnlyChanges}
          onToggleExpand={toggleExpand}
          onLoadMore={onLoadMore}
          classInfoMap={classInfoMap}
        />
      )}
    </div>
  );
}
