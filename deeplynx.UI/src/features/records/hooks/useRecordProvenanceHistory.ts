"use client";

import { useLanguage } from "@/core/providers/Language";
import { getAllClasses } from "@/shared/api/classServices";
import { ClassResponseDto, HistoricalRecordResponseDto } from "@/shared/types/responseDTOs";
import {
  ParsedProvenanceRecord,
  ProvenanceGraphNode,
} from "@/features/records/types/provenanceTypes";
import { getProvenanceHistory } from "@/features/records/api/provenanceServices";
import { getHistoricalRecord } from "@/features/records/api/historicalRecordServices";
import { useEffect, useMemo, useRef, useState, useTransition } from "react";
import toast from "react-hot-toast";
import {
  buildDifferenceTree,
  DifferenceRow,
  filterTreeForChanges,
  flattenVisibleTree,
  normalizeRecord,
} from "../components/RecordHistoryDifferenceUtils";

// ---------------------------------------------------------------------------
// JSON-LD helpers
// ---------------------------------------------------------------------------

// Strips a CURIE/IRI prefix, e.g. "prov:Activity" -> "Activity". 
function localName(type: string | undefined): string {
  if (!type) return "";
  const idx = type.lastIndexOf(":");
  const slashIdx = type.lastIndexOf("/");
  const hashIdx = type.lastIndexOf("#");
  const cut = Math.max(idx, slashIdx, hashIdx);
  return cut >= 0 ? type.slice(cut + 1) : type;
}

// Normalizes a JSON-LD property value into a list of referenced node ids.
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

const ASSOCIATED_WITH_KEYS = ["prov:wasAssociatedWith", "wasAssociatedWith"];
const GENERATED_BY_KEYS = ["prov:wasGeneratedBy", "wasGeneratedBy"];
const GENERATED_KEYS = ["prov:generated", "generated"];
const LABEL_KEYS = ["prov:label", "rdfs:label", "label", "name", "foaf:name"];
const HISTORICAL_RECORD_ID_KEYS = ["nexus:historicalRecordId", "historicalRecordId"];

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
export const FALLBACK_ACTOR_LABEL = "Unknown";

function isActivityNode(node: ProvenanceGraphNode): boolean {
  const name = localName(node["@type"]);
  return name === "Activity" || name in ACTIVITY_LABELS;
}

function isAgentNode(node: ProvenanceGraphNode): boolean {
  return localName(node["@type"]).toLowerCase() === "agent";
}

function isFileEntityNode(node: ProvenanceGraphNode): boolean {
  return localName(node["@type"]).toLowerCase().includes("file");
}

// Anything that isn't an Activity or an Agent is treated as an Entity.
function isEntityNode(node: ProvenanceGraphNode): boolean {
  return !isActivityNode(node) && !isAgentNode(node);
}

export interface ActivitySummary {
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
// Snapshot fields (used by the Selected/Comparison snapshot cards only)
//
// The snapshot card intentionally shows a fixed, curated set of fields
// (actor, activity type, historical record id) rather than every domain
// field on the historical record. The diff table, by contrast, uses the
// full HistoricalRecordResponseDto field set — see diffSelectedMap /
// diffComparisonMap below.
// ---------------------------------------------------------------------------

function extractHistoricalRecordId(
  node: ProvenanceGraphNode | undefined,
): string {
  if (!node) return "";
  const raw = getFirstDefined(node, HISTORICAL_RECORD_ID_KEYS);
  if (raw === null || raw === undefined) return "";
  return String(raw);
}

function buildSnapshotFields(
  entityNode: ProvenanceGraphNode | undefined,
  activity: ActivitySummary,
): Record<string, string> {
  return {
    actor: activity.actor,
    activityType: activity.label,
    historicalRecordId: extractHistoricalRecordId(entityNode),
  };
}

export interface RecordSummary {
  activity: ActivitySummary;
  fields: Record<string, string>;
}

function summarizeRecord(nodes: ProvenanceGraphNode[]): RecordSummary {
  const activityNode = nodes.find(isActivityNode);
  const entityNode = getPrimaryEntityNode(nodes, activityNode);
  const activity = summarizeActivity(nodes, activityNode);
  return {
    activity,
    fields: buildSnapshotFields(entityNode, activity),
  };
}

// ---------------------------------------------------------------------------
// Hook
// ---------------------------------------------------------------------------

// Stable empty-object reference reused whenever no record is selected for a
// slot, so memoized values downstream (differenceRows, differenceTree, etc.)
// don't see a "changed" dependency — and therefore don't recompute — on
// every render.
const EMPTY_FIELDS: Record<string, string> = {};

export function useRecordProvenanceHistory(
  organizationId: number,
  projectId: number,
  recordId: number,
) {
  const { t } = useLanguage();
  const placeholderValue = t.translations.RECORD_HISTORY_NOT_AVAILABLE || "N/A";

  const [records, setRecords] = useState<ParsedProvenanceRecord[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);

  const [primaryIndex, setPrimaryIndex] = useState<number | null>(null);
  const [comparisonIndex, setComparisonIndex] = useState<number | null>(null);

  // Full HistoricalRecordResponseDto for whichever version is currently
  // selected as primary/comparison, fetched on demand via a point-in-time
  // lookup (the provenance record's own createdAt). Used only by the diff
  // table (Properties + Record groups) — the snapshot cards use the curated
  // actor/activityType/historicalRecordId fields from recordSummaries.
  const [diffSelectedRecord, setDiffSelectedRecord] =
    useState<HistoricalRecordResponseDto | null>(null);
  const [diffComparisonRecord, setDiffComparisonRecord] =
    useState<HistoricalRecordResponseDto | null>(null);
  const [isLoadingSelectedSnapshot, setIsLoadingSelectedSnapshot] = useState(false);
  const [isLoadingComparisonSnapshot, setIsLoadingComparisonSnapshot] = useState(false);
  const snapshotCacheRef = useRef<Map<string, HistoricalRecordResponseDto>>(new Map());

  const [showOnlyChanges, setShowOnlyChangesState] = useState(false);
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
          "Failed to load classes in useRecordProvenanceHistory:",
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

  // Fetch the full point-in-time snapshot for the primary selection, used by
  // the diff table. ASSUMPTION: the provenance record's createdAt is a valid
  // point-in-time value for retrieving the HistoricalRecordResponseDto that
  // was live at that version (mirrors how the previous implementation used
  // each version's own lastUpdatedAt as the point-in-time parameter).
  useEffect(() => {
    if (primaryIndex === null || !records[primaryIndex]) {
      setDiffSelectedRecord(null);
      return;
    }

    const target = records[primaryIndex];
    const cacheKey = target.createdAt;
    const cached = snapshotCacheRef.current.get(cacheKey);
    if (cached) {
      setDiffSelectedRecord(cached);
      return;
    }

    let cancelled = false;
    const fetchSnapshot = async () => {
      setIsLoadingSelectedSnapshot(true);
      try {
        const snapshot = await getHistoricalRecord(
          organizationId,
          projectId,
          recordId,
          target.createdAt,
          false,
        );
        if (cancelled) return;
        snapshotCacheRef.current.set(cacheKey, snapshot);
        setDiffSelectedRecord(snapshot);
      } catch (error) {
        if (cancelled) return;
        console.error("Error fetching selected snapshot for diff:", error);
        setDiffSelectedRecord(null);
      } finally {
        if (!cancelled) setIsLoadingSelectedSnapshot(false);
      }
    };

    fetchSnapshot();
    return () => {
      cancelled = true;
    };
  }, [primaryIndex, records, organizationId, projectId, recordId]);

  // Same as above, for the comparison selection.
  useEffect(() => {
    if (comparisonIndex === null || !records[comparisonIndex]) {
      setDiffComparisonRecord(null);
      return;
    }

    const target = records[comparisonIndex];
    const cacheKey = target.createdAt;
    const cached = snapshotCacheRef.current.get(cacheKey);
    if (cached) {
      setDiffComparisonRecord(cached);
      return;
    }

    let cancelled = false;
    const fetchSnapshot = async () => {
      setIsLoadingComparisonSnapshot(true);
      try {
        const snapshot = await getHistoricalRecord(
          organizationId,
          projectId,
          recordId,
          target.createdAt,
          false,
        );
        if (cancelled) return;
        snapshotCacheRef.current.set(cacheKey, snapshot);
        setDiffComparisonRecord(snapshot);
      } catch (error) {
        if (cancelled) return;
        console.error("Error fetching comparison snapshot for diff:", error);
        setDiffComparisonRecord(null);
      } finally {
        if (!cancelled) setIsLoadingComparisonSnapshot(false);
      }
    };

    fetchSnapshot();
    return () => {
      cancelled = true;
    };
  }, [comparisonIndex, records, organizationId, projectId, recordId]);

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

  // Curated fields (actor / activity type / historical record id) — used by
  // the Selected/Comparison snapshot cards only. Memoized so the reference
  // only changes when the selection or underlying data actually changes.
  const selectedMap = useMemo(
    () => (primaryIndex !== null ? recordSummaries[primaryIndex].fields : EMPTY_FIELDS),
    [primaryIndex, recordSummaries],
  );
  const comparisonMap = useMemo(
    () => (comparisonIndex !== null ? recordSummaries[comparisonIndex].fields : EMPTY_FIELDS),
    [comparisonIndex, recordSummaries],
  );

  // Full field maps — used by the diff table only. Built from the on-demand
  // point-in-time snapshots fetched above.
  const diffSelectedMap = useMemo(
    () => normalizeRecord(diffSelectedRecord),
    [diffSelectedRecord],
  );
  const diffComparisonMap = useMemo(
    () => normalizeRecord(diffComparisonRecord),
    [diffComparisonRecord],
  );

  const differenceRows = useMemo<DifferenceRow[]>(() => {
    const keys = Array.from(
      new Set([...Object.keys(diffSelectedMap), ...Object.keys(diffComparisonMap)]),
    ).sort((a, b) => a.localeCompare(b));

    return keys.map((key) => {
      const current = diffSelectedMap[key] ?? placeholderValue;
      const compare = diffComparisonMap[key] ?? placeholderValue;
      return { field: key, current, compare, changed: current !== compare };
    });
  }, [diffSelectedMap, diffComparisonMap, placeholderValue]);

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

  const setShowOnlyChanges = (checked: boolean) => {
    startUiTransition(() => setShowOnlyChangesState(checked));
  };

  const onLoadMore = () => setMaxRenderedRows((prev) => prev + 300);

  return {
    isLoading,
    loadError,
    records,
    recordSummaries,
    primaryIndex,
    comparisonIndex,
    handleRowClick,
    isComparisonActive,
    selectedMap,
    comparisonMap,
    changedCount,
    flatRows,
    visibleRows,
    hasMoreRows,
    expandedRows,
    toggleExpand,
    showOnlyChanges,
    setShowOnlyChanges,
    isUiPending,
    onLoadMore,
    classInfoMap,
    isLoadingClasses,
    isLoadingSelectedSnapshot,
    isLoadingComparisonSnapshot,
    placeholderValue,
  };
}