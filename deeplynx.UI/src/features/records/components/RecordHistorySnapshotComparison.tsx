"use client";

import { useLanguage } from "@/core/providers/Language";
import { useMemo } from "react";
import RecordHistoryDifferenceTable from "./RecordHistoryDifferenceTable";
import { CompareMode, FlatDifferenceRow, compareFieldKeys } from "./RecordHistoryDifferenceUtils";

interface ClassInfo {
  name: string;
  isArchived: boolean;
}

const COMPARE_MODE: CompareMode = "manual" as CompareMode;

// ---------------------------------------------------------------------------
// Field key humanization
// ---------------------------------------------------------------------------

/**
 * Converts a raw field path like "nexus:historicalRecordId" or
 * "nexus:entityType.nested.value[0]" into a human-readable label like
 * "Historical Record ID" or "Entity Type / Nested / Value 1".
 */
export function humanizeFieldKey(key: string): string {
  if (!key) return key;

  const segments = key.split(".");

  const humanizedSegments = segments.map((segment, i) => {
    const arrayMatch = segment.match(/^(.*)\[(\d+)\]$/);
    let base = arrayMatch ? arrayMatch[1] : segment;
    const index = arrayMatch ? Number(arrayMatch[2]) + 1 : null;

    // Strip namespace prefix (e.g. "nexus:") only on the first segment.
    if (i === 0 && base.includes(":")) {
      base = base.slice(base.lastIndexOf(":") + 1);
    }

    const words = base
      .replace(/([a-z0-9])([A-Z])/g, "$1 $2")
      .replace(/([A-Z]+)([A-Z][a-z])/g, "$1 $2")
      .split(/[\s_-]+/)
      .filter(Boolean)
      .map((w) => {
        const titled = w.charAt(0).toUpperCase() + w.slice(1);
        return titled.toLowerCase() === "id" ? "ID" : titled;
      });

    const label = words.join(" ");
    return index !== null ? `${label} ${index}` : label;
  });

  return humanizedSegments.join(" / ");
}

// ---------------------------------------------------------------------------
// Small local replacement for RecordHistorySnapshotPropertiesCard.
// ---------------------------------------------------------------------------

function EntityFieldsCard({
  title,
  fields,
  placeholder,
  selectionPrompt,
}: {
  title: string;
  /** null = no record selected yet; {} = selected but no fields found */
  fields: Record<string, string> | null;
  placeholder: string;
  selectionPrompt: string;
}) {
  const entries = useMemo(
    () => (fields ? Object.entries(fields).sort((a, b) => compareFieldKeys(a[0], b[0])) : []),
    [fields],
  );

  const emptyMessage = fields === null ? selectionPrompt : placeholder;

  return (
    <div className="card border border-base-300/50 bg-base-100 shadow-sm">
      <div className="card-body p-3">
        <h4 className="card-title text-sm">{title}</h4>
        {entries.length === 0 ? (
          <p className="text-sm opacity-70">{emptyMessage}</p>
        ) : (
          <dl className="text-sm space-y-1">
            {entries.map(([key, value]) => (
              <div key={key} className="flex justify-between gap-3">
                <dt className="opacity-70 shrink-0">{humanizeFieldKey(key)}</dt>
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
  isLoadingSnapshot: boolean;
  isLoadingComparisonSnapshot: boolean;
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
  isLoadingSnapshot,
  isLoadingComparisonSnapshot,
  placeholderValue,
}: Props) {
  const { t } = useLanguage();

  const selectPrimaryPrompt =
    //t.translations.RECORD_HISTORY_SELECT_RECORD_PROMPT ||
    "Select a record to view its snapshot.";
  const selectComparisonPrompt =
    //t.translations.RECORD_HISTORY_SELECT_COMPARISON_PROMPT ||
    "Select another record to view its snapshot.";
  const selectComparisonForDiffPrompt =
    //t.translations.RECORD_HISTORY_SELECT_COMPARISON_FOR_DIFF_PROMPT ||
    "Select another record above to compare and see differences.";

  const isComparisonSelected = comparisonIndex !== null;

  return (
    <div className="xl:col-span-2 space-y-4">
      <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
        <EntityFieldsCard
          title={t.translations.RECORD_HISTORY_SELECTED_SNAPSHOT}
          fields={primaryIndex !== null ? selectedMap : null}
          placeholder={placeholderValue}
          selectionPrompt={selectPrimaryPrompt}
        />
        <EntityFieldsCard
          title={t.translations.RECORD_HISTORY_COMPARISON_SNAPSHOT}
          fields={isComparisonSelected ? comparisonMap : null}
          placeholder={placeholderValue}
          selectionPrompt={selectComparisonPrompt}
        />
      </div>

      {!isComparisonSelected ? (
        <div className="card border border-base-300/50 bg-base-100 shadow-sm">
          <div className="card-body">
            <p className="text-sm opacity-70">{selectComparisonForDiffPrompt}</p>
          </div>
        </div>
      ) : isLoadingClasses ? (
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
          isLoadingSnapshot={isLoadingSnapshot}
          isLoadingComparisonSnapshot={isLoadingComparisonSnapshot}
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