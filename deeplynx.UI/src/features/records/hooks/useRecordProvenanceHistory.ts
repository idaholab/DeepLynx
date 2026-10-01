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
import {
  buildDifferenceTree,
  DifferenceRow,
  filterTreeForChanges,
  flattenVisibleTree,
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
// Entity attributes 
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

export interface RecordSummary {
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
// Hook
// ---------------------------------------------------------------------------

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
    placeholderValue,
  };
}
