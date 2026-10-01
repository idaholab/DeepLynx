"use client";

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
}

export default function RecordProvenanceTimeline({
  records,
  recordSummaries,
  primaryIndex,
  comparisonIndex,
  onRowClick,
  isComparisonActive,
  changedCount,
  placeholderValue,
}: Props) {
  const orderedIndices = useMemo(() => {
    const selected = [primaryIndex, comparisonIndex].filter(
      (i): i is number => i !== null,
    );
    const rest = records.map((_, i) => i).filter((i) => !selected.includes(i));
    return { selected, rest };
  }, [records, primaryIndex, comparisonIndex]);

  const renderRow = (index: number, isFirst: boolean, isLast: boolean) => {
    const record = records[index];
    const summary = recordSummaries[index].activity;
    const isPrimary = index === primaryIndex;
    const isComparison = index === comparisonIndex;
    const isSelected = isPrimary || isComparison;
    const isCurrent = index === 0;
    const hasActor = summary.actor && summary.actor !== FALLBACK_ACTOR_LABEL;

    const dotColorClass = isPrimary
      ? "bg-primary border-primary"
      : isComparison
        ? "bg-accent border-accent"
        : "bg-base-100 border-base-300";
    const cardColorClass = isPrimary
      ? "bg-primary/10"
      : isComparison
        ? "bg-accent/10"
        : "hover:bg-base-200";

    return (
      <button
        key={`${record.id}-${record.createdAt}`}
        type="button"
        onClick={() => onRowClick(index)}
        className={`w-full text-left flex items-stretch gap-3 px-3 rounded-lg transition-colors ${cardColorClass}`}
      >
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
            {hasActor && !isSelected && (
              <span className="text-sm opacity-60">by {summary.actor}</span>
            )}
            {isComparison && (
              <span className="badge badge-sm badge-outline">Comparing</span>
            )}
          </div>

          {isSelected && (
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
                Current
              </span>
            )}
          </div>
        </div>
      </button>
    );
  };

  return (
    <div className="xl:col-span-1">
      <div className="card border border-base-300/50 bg-base-100 shadow-sm">
        <div className="card-body p-3">
          <h3 className="font-semibold text-base mb-2">Event Lineage</h3>
          <div className="flex items-center justify-between mb-2">
            <span className="font-semibold">Versions: {records.length}</span>
            {isComparisonActive && (
              <span className="text-sm opacity-80">
                Changes highlighted: {changedCount}
              </span>
            )}
          </div>

          <div className="max-h-[32rem] overflow-y-auto relative">
            {orderedIndices.selected.length > 0 && (
              <div className="sticky top-0 z-10 bg-base-100">
                {orderedIndices.selected.map((i, pos) =>
                  renderRow(
                    i,
                    pos === 0,
                    pos === orderedIndices.selected.length - 1,
                  ),
                )}
                <div className="border-b border-base-300/50 mb-1" />
              </div>
            )}
            {orderedIndices.rest.map((i, pos) =>
              renderRow(i, pos === 0, pos === orderedIndices.rest.length - 1),
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
