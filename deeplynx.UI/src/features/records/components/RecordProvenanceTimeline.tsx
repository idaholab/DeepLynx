"use client";

import { useLanguage } from "@/core/providers/Language";
import { useMemo } from "react";
import {
  ParsedProvenanceRecord,
} from "@/features/records/types/provenanceTypes";
import { formatRecordHistoryDate } from "./RecordHistoryDate";
import { FALLBACK_ACTOR_LABEL, RecordSummary } from "../hooks/useRecordProvenanceHistory";

interface Props {
  records: ParsedProvenanceRecord[];
  recordSummaries: RecordSummary[];
  primaryIndex: number | null;
  comparisonIndex: number | null;
  onRowClick: (index: number) => void;
  isComparisonActive: boolean;
  changedCount: number;
  placeholderValue: string;
  maxHeight?: number | null;
}

type RowVariant = "sticky" | "normal" | "ghost";

export default function RecordProvenanceTimeline({
  records,
  recordSummaries,
  primaryIndex,
  comparisonIndex,
  onRowClick,
  placeholderValue,
  maxHeight,
}: Props) {
  const { t } = useLanguage();

  const orderedIndices = useMemo(() => {
    const selected = [primaryIndex, comparisonIndex].filter(
      (i): i is number => i !== null,
    );
    const all = records.map((_, i) => i);
    return { selected, all };
  }, [records, primaryIndex, comparisonIndex]);

  const renderRow = (
    index: number,
    isFirst: boolean,
    isLast: boolean,
    variant: RowVariant,
  ) => {
    const record = records[index];
    const summary = recordSummaries[index].activity;
    const isPrimary = index === primaryIndex;
    const isComparison = index === comparisonIndex;
    const isSelected = isPrimary || isComparison;
    const isCurrent = index === 0;
    const hasActor = summary.actor && summary.actor !== FALLBACK_ACTOR_LABEL;
    const isGhost = variant === "ghost";
    const showSelectedStyle = isSelected && variant === "sticky";

    const dotColorClass = showSelectedStyle
      ? isPrimary
        ? "bg-primary border-primary"
        : "bg-accent border-accent"
      : "bg-base-100 border-base-300";
    const cardColorClass = showSelectedStyle
      ? isPrimary
        ? "bg-primary/10"
        : "bg-accent/10"
      : isGhost
        ? ""
        : "hover:bg-base-200";

    const content = (
      <>
        <div className="flex flex-col items-center w-4 shrink-0">
          <span
            className={`w-px flex-1 pointer-events-none ${
              isFirst ? "bg-transparent" : "bg-base-300"
            }`}
          />
          <span
            className={`w-3 h-3 rounded-full border-2 shrink-0 pointer-events-none ${dotColorClass}`}
          />
          <span
            className={`w-px flex-1 pointer-events-none ${
              isLast ? "bg-transparent" : "bg-base-300"
            }`}
          />
        </div>

        <div className="flex-1 min-w-0 py-3">
          <div className="flex items-center gap-2 flex-wrap">
            <span className="font-semibold">{summary.label}</span>
            {hasActor && !showSelectedStyle && (
              <span className="text-sm opacity-60">by {summary.actor}</span>
            )}
            {isComparison && variant === "sticky" && (
              <span className="badge badge-sm badge-outline">Comparing</span>
            )}
          </div>

          {showSelectedStyle && (
            <div className="text-sm opacity-60 mt-0.5">
              {summary.actor} ·{" "}
              {formatRecordHistoryDate(record.createdAt, placeholderValue)}
            </div>
          )}

          <div className="flex items-center gap-2 flex-wrap mt-1.5">
            {summary.derivedFileCount > 0 && (
              <span className="badge badge-sm badge-ghost">
                {summary.derivedFileCount} derived file
                {summary.derivedFileCount > 1 ? "s" : ""}
              </span>
            )}
            {isCurrent && (
              <span className="badge badge-sm badge-success badge-outline">
                {t.translations.CURRENT}
              </span>
            )}
          </div>
        </div>
      </>
    );

    if (isGhost) {
      return (
        <button
          key={`${record.id}-${record.createdAt}-ghost`}
          type="button"
          onClick={() => onRowClick(index)}
          className={`w-full text-left flex items-stretch gap-3 px-3 rounded-lg opacity-40 hover:opacity-70 transition-opacity ${cardColorClass}`}
        >
          {content}
        </button>
      );
    }

    return (
      <button
        key={`${record.id}-${record.createdAt}-${variant}`}
        type="button"
        onClick={() => onRowClick(index)}
        className={`w-full text-left flex items-stretch gap-3 px-3 rounded-lg transition-colors ${cardColorClass}`}
      >
        {content}
      </button>
    );
  };

  return (
    <div className="xl:col-span-1">
      <div
        className="card border border-base-300/50 bg-base-100 shadow-sm flex flex-col overflow-hidden"
        style={maxHeight ? { maxHeight: `${maxHeight}px` } : undefined}
      >
        <div className="card-body p-3 flex flex-col flex-1 min-h-0">
          <h3 className="font-semibold text-base mb-2 shrink-0">{t.translations.EVENT_LINEAGE}</h3>
          <div className="flex items-center justify-between mb-2 shrink-0">
            <span className="font-semibold">{t.translations.RECORD_HISTORY_VERSIONS}: {records.length}</span>
          </div>

          <div className="flex-1 min-h-0 overflow-y-auto relative">
            {orderedIndices.selected.length > 0 && (
              <div className="sticky top-0 z-10 bg-base-100">
                {orderedIndices.selected.map((i, pos) =>
                  renderRow(
                    i,
                    pos === 0,
                    pos === orderedIndices.selected.length - 1,
                    "sticky",
                  ),
                )}
                <div className="mb-4" />
              </div>
            )}
            {orderedIndices.all.map((i, pos) =>
              renderRow(
                i,
                pos === 0,
                pos === orderedIndices.all.length - 1,
                orderedIndices.selected.includes(i) ? "ghost" : "normal",
              ),
            )}
          </div>
        </div>
      </div>
    </div>
  );
}