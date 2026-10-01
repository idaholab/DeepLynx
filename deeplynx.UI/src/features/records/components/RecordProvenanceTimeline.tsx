"use client";

import { useLanguage } from "@/core/providers/Language";
import { getAllClasses } from "@/shared/api/classServices";
import { ClassResponseDto } from "@/shared/types/responseDTOs";
import {
  ParsedProvenanceRecord,
  ProvenanceGraphNode,
} from "@/features/records/types/provenanceTypes";
import { getProvenanceHistory } from "@/features/records/api/provenanceServices";
import { useEffect, useMemo, useState, useTransition } from "react";
import toast from "react-hot-toast";
import { formatRecordHistoryDate } from "./RecordHistoryDate";
import RecordHistoryDifferenceTable from "./RecordHistoryDifferenceTable";
import {
  buildDifferenceTree,
  CompareMode,
  DifferenceRow,
  filterTreeForChanges,
  flattenVisibleTree,
} from "./RecordHistoryDifferenceUtils";

// ---------------------------------------------------------------------------
// JSON-LD helpers
// ---------------------------------------------------------------------------

/** Strips a CURIE/IRI prefix, e.g. "prov:Activity" -> "Activity". */
function localName(type: string | undefined): string {
  if (!type) return "";
  const idx = type.lastIndexOf(":");
  const slashIdx = type.lastIndexOf("/");
  const hashIdx = type.lastIndexOf("#");
  const cut = Math.max(idx, slashIdx, hashIdx);
  return cut >= 0 ? type.slice(cut + 1) : type;
}

/**
 * Normalizes a JSON-LD property value into a list of referenced node ids.
 * Handles string ids, single {"@id": ...} refs, and arrays of either.
 */
function resolveRefs(value: unknown): string[] {
  if (value == null) return [];
  const arr = Array.isArray(value) ? value : [value];
  return arr
    .map((v) => {
      if (typeof v === "string") return v;
      if (v && typeof v === "object" && "@id" in (v as Record<string, unknown>)) {
        return String((v as Record<string, unknown>)["@id"]);
      }
      return null;
    })
    .filter((v): v is string => v !== null);
}

/** ASSUMPTION (2): candidate property keys for relations/labels, in priority order. */
const ASSOCIATED_WITH_KEYS = ["prov:wasAssociatedWith", "wasAssociatedWith"];
const GENERATED_BY_KEYS = ["prov:wasGeneratedBy", "wasGeneratedBy"];
const GENERATED_KEYS = ["prov:generated", "generated"];
const LABEL_KEYS = ["prov:label", "rdfs:label", "label", "name", "foaf:name"];

function getFirstDefined(node: ProvenanceGraphNode, keys: string[]): unknown {
  for (const key of keys) {
    if (key in node) return (node as Record<string, unknown>)[key];
  }
  return undefined;
}

function nodeLabel(node: ProvenanceGraphNode | undefined): string | null {
  if (!node) return null;
  const raw = getFirstDefined(node, LABEL_KEYS);
  if (typeof raw === "string") return raw;

  const userId = (node as Record<string, unknown>)["nexus:userId"];
  if (typeof userId === "number" || typeof userId === "string") {
    return `User ${userId}`;
  }

  return node["@id"] ?? null;
}

function findNodeById(
  nodes: ProvenanceGraphNode[],
  id: string | undefined,
): ProvenanceGraphNode | undefined {
  if (!id) return undefined;
  return nodes.find((n) => n["@id"] === id);
}

// ---------------------------------------------------------------------------
// PROV-O node classification
// ---------------------------------------------------------------------------

const ACTIVITY_LABELS: Record<string, string> = {
  "create-record": "Record created",
  "update-record": "Record updated",
  "update-file-content-hash": "File replaced",
  "attach-tag": "Tag attached",
  "detach-tag": "Tag detached",
  "attach-label": "Label attached",
  "detach-label": "Label detached",
  "archive-record": "Record archived",
  "unarchive-record": "Record unarchived",
  "delete-record": "Record deleted",
  "request-embedding": "Embedding requested",
};

const FALLBACK_ACTIVITY_LABEL = "Record updated";
const FALLBACK_ACTOR_LABEL = "Unknown";

function isActivityNode(node: ProvenanceGraphNode): boolean {
  const name = localName(node["@type"]);
  return name === "Activity" || name in ACTIVITY_LABELS;
}

function isAgentNode(node: ProvenanceGraphNode): boolean {
  return localName(node["@type"]).toLowerCase() === "agent";
}

/** ASSUMPTION (4): file entities are identified by "file" appearing in their type name. */
function isFileEntityNode(node: ProvenanceGraphNode): boolean {
  return localName(node["@type"]).toLowerCase().includes("file");
}

/** Anything that isn't an Activity or an Agent is treated as an Entity. */
function isEntityNode(node: ProvenanceGraphNode): boolean {
  return !isActivityNode(node) && !isAgentNode(node);
}

interface ActivitySummary {
  label: string;
  actor: string;
  derivedFileCount: number;
}

function summarizeActivity(
  nodes: ProvenanceGraphNode[],
  activityNode: ProvenanceGraphNode | undefined,
): ActivitySummary {
  if (!activityNode) {
    return { label: FALLBACK_ACTIVITY_LABEL, actor: FALLBACK_ACTOR_LABEL, derivedFileCount: 0 };
  }

  const activity = getFirstDefined(activityNode, ["nexus:action"]);
  const label =
    (typeof activity === "string" && ACTIVITY_LABELS[activity]) || FALLBACK_ACTIVITY_LABEL;

  const agentRefs = resolveRefs(getFirstDefined(activityNode, ASSOCIATED_WITH_KEYS));
  const agentNode = findNodeById(nodes, agentRefs[0]);
  const actor = nodeLabel(agentNode) || FALLBACK_ACTOR_LABEL;

  const fileEntities = nodes.filter(isFileEntityNode);
  const viaEntity = fileEntities.filter((entity) => {
    const genRefs = resolveRefs(getFirstDefined(entity, GENERATED_BY_KEYS));
    return genRefs.includes(activityNode["@id"]);
  }).length;

  const generatedRefs = resolveRefs(getFirstDefined(activityNode, GENERATED_KEYS));
  const viaActivity = generatedRefs.filter((id) => {
    const entity = findNodeById(nodes, id);
    return entity && isFileEntityNode(entity);
  }).length;

  return { label, actor, derivedFileCount: Math.max(viaEntity, viaActivity) };
}

/** ASSUMPTION (5): picks the Entity node representing the record's own state. */
function getPrimaryEntityNode(
  nodes: ProvenanceGraphNode[],
  activityNode: ProvenanceGraphNode | undefined,
): ProvenanceGraphNode | undefined {
  const entities = nodes.filter(isEntityNode);
  const nonFileEntities = entities.filter((n) => !isFileEntityNode(n));

  if (activityNode) {
    const viaEntity = nonFileEntities.find((e) =>
      resolveRefs(getFirstDefined(e, GENERATED_BY_KEYS)).includes(
        activityNode["@id"],
      ),
    );
    if (viaEntity) return viaEntity;

    const generatedRefs = resolveRefs(getFirstDefined(activityNode, GENERATED_KEYS));
    const viaActivity = nonFileEntities.find((e) =>
      generatedRefs.includes(e["@id"]),
    );
    if (viaActivity) return viaActivity;
  }

  return nonFileEntities[0] ?? entities[0];
}

// ---------------------------------------------------------------------------
// Entity attributes -> flat diff map
// ---------------------------------------------------------------------------

const RESERVED_KEYS = new Set(["@id", "@type", "@context"]);

/** ASSUMPTION (6): domain field values live under non "prov:"-prefixed keys. */
function isDomainFieldKey(key: string): boolean {
  return !RESERVED_KEYS.has(key) && !key.startsWith("prov:");
}

function flattenValue(path: string, value: unknown, out: Record<string, string>) {
  if (value === null || value === undefined) {
    out[path] = "";
    return;
  }
  if (Array.isArray(value)) {
    const allPrimitive = value.every((v) => v === null || typeof v !== "object");
    if (allPrimitive) {
      out[path] = value.map((v) => String(v)).join(", ");
    } else {
      value.forEach((v, i) => flattenValue(`${path}[${i}]`, v, out));
    }
    return;
  }
  if (typeof value === "object") {
    Object.entries(value as Record<string, unknown>).forEach(([k, v]) =>
      flattenValue(`${path}.${k}`, v, out),
    );
    return;
  }
  out[path] = String(value);
}

function extractEntityFields(
  node: ProvenanceGraphNode | undefined,
): Record<string, string> {
  if (!node) return {};
  const out: Record<string, string> = {};
  Object.entries(node)
    .filter(([key]) => isDomainFieldKey(key))
    .forEach(([key, value]) => flattenValue(key, value, out));
  return out;
}

interface RecordSummary {
  activity: ActivitySummary;
  fields: Record<string, string>;
}

function summarizeRecord(nodes: ProvenanceGraphNode[]): RecordSummary {
  const activityNode = nodes.find(isActivityNode);
  const entityNode = getPrimaryEntityNode(nodes, activityNode);
  return {
    activity: summarizeActivity(nodes, activityNode),
    fields: extractEntityFields(entityNode),
  };
}

// ---------------------------------------------------------------------------
// Small local replacement for RecordHistorySnapshotPropertiesCard
// (that component's props are typed for HistoricalRecordResponseDto and
// don't fit arbitrary entity attributes, so this renders the flattened
// field map directly instead).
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

// ---------------------------------------------------------------------------
// Component
// ---------------------------------------------------------------------------

interface Props {
  organizationId: number;
  projectId: number;
  recordId: number;
}

const COMPARE_MODE: CompareMode = "manual" as CompareMode;

export default function RecordProvenanceTimeline({
  organizationId,
  projectId,
  recordId,
}: Props) {
  const { t } = useLanguage();
  const placeholderValue = t.translations.RECORD_HISTORY_NOT_AVAILABLE || "N/A";

  // Most-recent-first order for display.
  const [records, setRecords] = useState<ParsedProvenanceRecord[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);

  // Nothing selected on load — user picks primary/comparison by clicking.
  const [primaryIndex, setPrimaryIndex] = useState<number | null>(null);
  const [comparisonIndex, setComparisonIndex] = useState<number | null>(null);

  const [showOnlyChanges, setShowOnlyChanges] = useState(false);
  const [expandedRows, setExpandedRows] = useState<Set<string>>(new Set());
  const [maxRenderedRows, setMaxRenderedRows] = useState(300);
  const [isUiPending, startUiTransition] = useTransition();

  const [classes, setClasses] = useState<ClassResponseDto[]>([]);
  const [isLoadingClasses, setIsLoadingClasses] = useState(true);

  const classInfoMap = useMemo(() => {
    const map: Record<number, { name: string; isArchived: boolean }> = {};
    classes.forEach((cls) => {
      map[cls.id] = { name: cls.name, isArchived: cls.isArchived };
    });
    return map;
  }, [classes]);

  useEffect(() => {
    let cancelled = false;

    const fetchHistory = async () => {
      setIsLoading(true);
      setLoadError(null);
      try {
        const result = await getProvenanceHistory(
          organizationId,
          projectId,
          recordId,
        );
        if (cancelled) return;

        const sorted = [...result.records].sort(
          (a, b) => new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime(),
        );

        setRecords(sorted);
        setPrimaryIndex(sorted.length > 0 ? 0 : null);
        setComparisonIndex(null);
      } catch (error) {
        if (cancelled) return;
        console.error(
          `Error fetching provenance history for record ${recordId}:`,
          error,
        );
        setRecords([]);
        setLoadError(t.translations.FAILED_TO_LOAD_RECORD_HISTORY);
        toast.error(t.translations.FAILED_TO_LOAD_RECORD_HISTORY);
      } finally {
        if (!cancelled) setIsLoading(false);
      }
    };

    fetchHistory();
    return () => {
      cancelled = true;
    };
  }, [
    organizationId,
    projectId,
    recordId,
    t.translations.FAILED_TO_LOAD_RECORD_HISTORY,
  ]);

  useEffect(() => {
    if (!projectId) {
      setClasses([]);
      setIsLoadingClasses(false);
      return;
    }

    let cancelled = false;
    const loadClasses = async () => {
      setIsLoadingClasses(true);
      try {
        const { items } = await getAllClasses(projectId, false);
        if (!cancelled) setClasses(items);
      } catch (error) {
        console.error(
          "Failed to load classes in RecordProvenanceTimeline:",
          error,
        );
        if (!cancelled) setClasses([]);
      } finally {
        if (!cancelled) setIsLoadingClasses(false);
      }
    };

    loadClasses();
    return () => {
      cancelled = true;
    };
  }, [projectId]);

  // Selection model:
  // - nothing selected -> click sets primary
  // - primary set, click elsewhere -> sets/replaces comparison (triggers diff)
  // - click a selected row -> deselects it; deselecting primary promotes an
  //   existing comparison into the primary slot
  const handleRowClick = (index: number) => {
    startUiTransition(() => {
      if (index === primaryIndex) {
        setPrimaryIndex(comparisonIndex);
        setComparisonIndex(null);
        return;
      }
      if (index === comparisonIndex) {
        setComparisonIndex(null);
        return;
      }
      if (primaryIndex === null) {
        setPrimaryIndex(index);
        return;
      }
      setComparisonIndex(index);
    });
  };

  const recordSummaries = useMemo(
    () => records.map((record) => summarizeRecord(record.provenanceJson)),
    [records],
  );

  const activeRecord = primaryIndex !== null ? records[primaryIndex] : null;
  const comparisonRecord =
    comparisonIndex !== null ? records[comparisonIndex] : null;
  const isComparisonActive = activeRecord !== null && comparisonRecord !== null;

  const selectedMap = primaryIndex !== null ? recordSummaries[primaryIndex].fields : {};
  const comparisonMap =
    comparisonIndex !== null ? recordSummaries[comparisonIndex].fields : {};

  const differenceRows = useMemo<DifferenceRow[]>(() => {
    const keys = Array.from(
      new Set([...Object.keys(selectedMap), ...Object.keys(comparisonMap)]),
    ).sort((a, b) => a.localeCompare(b));

    return keys.map((key) => {
      const current = selectedMap[key] ?? placeholderValue;
      const compare = comparisonMap[key] ?? placeholderValue;
      return { field: key, current, compare, changed: current !== compare };
    });
  }, [selectedMap, comparisonMap, placeholderValue]);

  const differenceTree = useMemo(
    () => buildDifferenceTree(differenceRows),
    [differenceRows],
  );
  const changedOnlyDifferenceTree = useMemo(
    () => filterTreeForChanges(differenceTree),
    [differenceTree],
  );
  const differenceTreeToRender = useMemo(
    () => (showOnlyChanges ? changedOnlyDifferenceTree : differenceTree),
    [showOnlyChanges, changedOnlyDifferenceTree, differenceTree],
  );
  const changedCount = useMemo(
    () => differenceRows.filter((row) => row.changed).length,
    [differenceRows],
  );
  const flatRows = useMemo(
    () => flattenVisibleTree(differenceTreeToRender, expandedRows),
    [differenceTreeToRender, expandedRows],
  );
  const visibleRows = useMemo(
    () => flatRows.slice(0, maxRenderedRows),
    [flatRows, maxRenderedRows],
  );
  const hasMoreRows = visibleRows.length < flatRows.length;

  useEffect(() => {
    setMaxRenderedRows(300);
  }, [showOnlyChanges, activeRecord?.createdAt, comparisonRecord?.createdAt]);

  useEffect(() => {
    setExpandedRows((prev) => {
      if (prev.size > 0) return prev;
      const defaults = new Set<string>();
      differenceTree.forEach((node) => defaults.add(node.id));
      return defaults;
    });
  }, [differenceTree]);

  const toggleExpand = (id: string) => {
    setExpandedRows((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };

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
        onClick={() => handleRowClick(index)}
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

  if (isLoading) {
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

  if (loadError) {
    return (
      <div className="mt-4 alert alert-error">
        <span>{loadError}</span>
      </div>
    );
  }

  if (records.length === 0) {
    return (
      <div className="card mt-4 border border-base-300/50 bg-base-100 shadow-sm">
        <div className="card-body">
          <h3 className="card-title">{t.translations.PROVENANCE}</h3>
          <p className="opacity-80">
            {t.translations.NO_HISTORICAL_VERSIONS_FOUND_FOR_RECORD}
          </p>
        </div>
      </div>
    );
  }

  return (
    <div className="mt-4 grid grid-cols-1 xl:grid-cols-3 gap-4">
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
            totalRowCount={flatRows.length}
            onShowOnlyChangesChange={(checked) =>
              startUiTransition(() => setShowOnlyChanges(checked))
            }
            onToggleExpand={toggleExpand}
            onLoadMore={() => setMaxRenderedRows((prev) => prev + 300)}
            classInfoMap={classInfoMap}
          />
        )}
      </div>
    </div>
  );
}