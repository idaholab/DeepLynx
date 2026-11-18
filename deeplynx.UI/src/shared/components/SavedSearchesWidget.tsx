"use client";

import { useEffect, useRef, useState, useCallback, useMemo } from "react";
import { useRouter } from "next/navigation";
import Link from 'next/link';
import {
  FunnelIcon,
  MagnifyingGlassIcon,
  PlayIcon,
  ChevronDownIcon,
  XMarkIcon,
  TrashIcon,
} from "@heroicons/react/24/outline";
import { CheckIcon } from "@heroicons/react/20/solid";
import { format, formatDistanceToNow } from "date-fns";

import { useLanguage } from "@/core/providers/Language";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import { paths } from "@/core/router/paths";
import { getSavedSearches, deleteSavedSearch } from "@/shared/api/savedSearchServices";
import {
  SavedSearchFilterRequest,
  SearchConditionDto,
  ExecuteSavedSearchRequest,
} from "@/shared/types/requestDTOs";
import {
  SavedSearchesResponseDto,
  ProjectResponseDto,
} from "@/shared/types/responseDTOs";
import ProjectDropdown from "@/shared/components/ProjectDropdown";
import PaginationControls from "./PaginationControls";

// ─── Types ────────────────────────────────────────────────────────────────────

type Scope = "project" | "org" | "catalog";

type Props = {
  scope: Scope;
  /** Required in org mode — list of all projects in the org */
  projects?: ProjectResponseDto[];
  /**
   * Catalog mode — the page's current project selection (empty = all projects).
   * Carried into the run URL so running a saved search keeps that scope.
   */
  catalogProjectIds?: string[];
};

// ─── Helpers ──────────────────────────────────────────────────────────────────

function operatorLabel(op: string): string {
  const map: Record<string, string> = {
    "=": "=",
    "<": "<",
    ">": ">",
    LIKE: "contains",
    KEY_VALUE: "key/value",
  };
  return map[op] ?? op;
}

const EMPTY_FILTERS: SavedSearchFilterRequest = {
  name: "",
  textSearch: "",
  lastUpdatedBefore: undefined,
  lastUpdatedAfter: undefined,
};

const WIDGET_CARD_CLASS =
  "card bg-base-100 border border-base-300/50 shadow-sm hover:shadow-md transition-all flex flex-col overflow-hidden";
const EMBEDDED_WIDGET_CLASS = "flex flex-col overflow-hidden";

// ─── Sub-components ───────────────────────────────────────────────────────────

function ConnectorBadge({ connector }: { connector: string }) {
  const isOr = connector === "OR";
  return (
    <span
      className={`text-[10px] font-bold tracking-wide px-1.5 py-0.5 rounded border ${isOr
        ? "bg-warning/10 text-warning border-warning/30"
        : "bg-info/10 text-info border-info/30"
        }`}
    >
      {connector}
    </span>
  );
}

function FilterPill({ filter }: { filter: SearchConditionDto }) {
  const isKV = filter.operator === "KEY_VALUE";

  return (
    <span className="inline-flex items-center gap-1 text-[11px] bg-base-200 text-base-content/80 border border-base-300/50 px-2 py-0.5 rounded whitespace-nowrap font-medium">
      <span className="text-base-content/60">{filter.filter}</span>
      <span className="text-base-content/40 font-normal">
        {operatorLabel(filter.operator)}
      </span>
      {isKV ? (
        <span className={filter.json ? "" : "italic text-base-content/30"}>
          {filter.json || "null"}
        </span>
      ) : (
        <span className={filter.value ? "" : "italic text-base-content/30"}>
          {filter.value || "null"}
        </span>
      )}
    </span>
  );
}

function QueryBreakdown({ query }: { query: SavedSearchesResponseDto }) {
  return (
    <div className="flex flex-col gap-1.5">
      {query.query.textSearch && (
        <div className="flex items-center gap-1.5">
          <span className="text-[10px] font-bold tracking-wide bg-secondary/10 text-secondary border border-secondary/30 px-1.5 py-0.5 rounded">
            TEXT
          </span>
          <span className="text-[11px] bg-base-200 text-base-content/80 border border-base-300/50 px-2 py-0.5 rounded italic">
            "{query.query.textSearch}"
          </span>
        </div>
      )}
      {(query.query.filter ?? []).map((f, i) => (
        <div key={i} className="flex items-center gap-1.5 flex-wrap">
          {f.connector ? (
            <ConnectorBadge connector={f.connector} />
          ) : query.query.textSearch ? (
            <ConnectorBadge connector="AND" />
          ) : (
            <span className="w-8" />
          )}
          <FilterPill filter={f} />
        </div>
      ))}
    </div>
  );
}

function FilterPanel({
  filters,
  onChange,
  onClose,
}: {
  filters: SavedSearchFilterRequest;
  onChange: (f: SavedSearchFilterRequest) => void;
  onClose: () => void;
}) {
  const { t } = useLanguage();
  const [local, setLocal] = useState<SavedSearchFilterRequest>(filters);
  const set = <K extends keyof SavedSearchFilterRequest>(
    key: K,
    val: SavedSearchFilterRequest[K],
  ) => setLocal((prev) => ({ ...prev, [key]: val }));

  return (
    <div className="absolute top-[calc(100% px)] right-0 z-50 bg-base-100 border border-base-300/50 rounded-xl shadow-xl w-72 p-4">
      <div className="flex justify-between items-center mb-3">
        <span className="text-sm font-semibold text-base-content">
          {t.translations.FILTER_SEARCHES}
        </span>
        <button onClick={onClose} className="btn btn-ghost btn-xs btn-circle">
          <XMarkIcon className="w-3.5 h-3.5" />
        </button>
      </div>

      <div className="flex flex-col gap-3">
        {/* TextSearch */}
        <div>
          <label className="text-[11px] font-semibold text-base-content/50 uppercase tracking-wide block mb-1">
            {t.translations.TEXT_SEARCH_TERM}
          </label>
          <input
            value={local.textSearch ?? ""}
            onChange={(e) => set("textSearch", e.target.value)}
            placeholder={t.translations.CONTAINS_TEXT_SEARCH}
            className="input input-sm input-bordered w-full bg-base-200"
          />
        </div>

        {/* Date range */}
        <div>
          <label className="text-[11px] font-semibold text-base-content/50 uppercase tracking-wide block mb-1">
            {t.translations.LAST_UPDATED}
          </label>
          <div className="flex gap-2 items-center">
            <div className="flex-1">
              <p className="text-[11px] text-base-content/40 mb-1">{t.translations.AFTER}</p>
              <input
                type="date"
                value={
                  local.lastUpdatedAfter
                    ? format(new Date(local.lastUpdatedAfter), "yyyy-MM-dd")
                    : ""
                }
                onChange={(e) =>
                  set(
                    "lastUpdatedAfter",
                    e.target.value ? new Date(e.target.value) : undefined,
                  )
                }
                className="input input-xs input-bordered w-full bg-base-200"
              />
            </div>
            <span className="text-base-content/20 mt-4">—</span>
            <div className="flex-1">
              <p className="text-[11px] text-base-content/40 mb-1">{t.translations.BEFORE}</p>
              <input
                type="date"
                value={
                  local.lastUpdatedBefore
                    ? format(new Date(local.lastUpdatedBefore), "yyyy-MM-dd")
                    : ""
                }
                onChange={(e) =>
                  set(
                    "lastUpdatedBefore",
                    e.target.value ? new Date(e.target.value) : undefined,
                  )
                }
                className="input input-xs input-bordered w-full bg-base-200"
              />
            </div>
          </div>
        </div>
      </div>

      <div className="flex gap-2 mt-4 pt-3 border-t border-base-300/50">
        <button
          onClick={() => {
            setLocal(EMPTY_FILTERS);
            onChange(EMPTY_FILTERS);
          }}
          className="btn btn-ghost btn-sm flex-1"
        >
          {t.translations.CLEAR}
        </button>
        <button
          onClick={() => {
            onChange(local);
            onClose();
          }}
          className="btn btn-primary btn-sm flex-1"
        >
          {t.translations.APPLY}
        </button>
      </div>
    </div>
  );
}

// ─── Active Filter Chip ───────────────────────────────────────────────────────

function FilterChip({
  label,
  onRemove,
}: {
  label: string;
  onRemove: () => void;
}) {
  return (
    <span className="inline-flex items-center gap-1 bg-primary/10 border border-primary/20 text-primary text-[11px] font-medium px-2 py-0.5 rounded-md">
      {label}
      <button
        onClick={onRemove}
        className="hover:text-primary/60 transition-colors"
      >
        <XMarkIcon className="w-3 h-3" />
      </button>
    </span>
  );
}

// ─── Delete Confirmation Modal ────────────────────────────────────────────────

function DeleteConfirmModal({
  searchName,
  onConfirm,
  onCancel,
  isDeleting,
}: {
  searchName: string;
  onConfirm: () => void;
  onCancel: () => void;
  isDeleting: boolean;
}) {
  const { t } = useLanguage();

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center">
      {/* Backdrop */}
      <div
        className="absolute inset-0 bg-black/40 backdrop-blur-sm"
        onClick={onCancel}
      />
      {/* Modal */}
      <div className="relative bg-base-100 border border-base-300/50 rounded-xl shadow-2xl w-full max-w-sm mx-4 p-5">
        <div className="flex items-start gap-3 mb-4">
          <div className="w-9 h-9 rounded-lg bg-error/10 flex items-center justify-center shrink-0 mt-0.5">
            <TrashIcon className="w-4.5 h-4.5 text-error" />
          </div>
          <div>
            <h3 className="text-sm font-semibold text-base-content">
              {t.translations.DELETE_SAVED_SEARCH}
            </h3>
            <p className="text-xs text-base-content/50 mt-1">
              <span className="font-medium text-base-content/70">
                "{searchName}"
              </span>{" "}
              {t.translations.DELETE_SAVED_SEARCH_WARNING}
            </p>
          </div>
        </div>
        <div className="flex gap-2 justify-end">
          <button
            onClick={onCancel}
            disabled={isDeleting}
            className="btn btn-ghost btn-sm"
          >
            {t.translations.CANCEL}
          </button>
          <button
            onClick={onConfirm}
            disabled={isDeleting}
            className="btn btn-error btn-sm gap-1.5"
          >
            {isDeleting ? (
              <>
                <span className="loading loading-spinner loading-xs" />
                {t.translations.DELETING}
              </>
            ) : (
              <>
                <TrashIcon className="w-3.5 h-3.5" />
                {t.translations.DELETE}
              </>
            )}
          </button>
        </div>
      </div>
    </div>
  );
}

// ─── Main Widget ──────────────────────────────────────────────────────────────

export default function SavedSearchesWidget({
  scope,
  projects = [],
  catalogProjectIds = [],
}: Props) {
  const { t } = useLanguage();
  const router = useRouter();
  const { organization } = useOrganizationSession();
  const { project } = useProjectSession();
  const { projectId } = project ?? {};

  const isOrg = scope === "org";
  const isCatalog = scope === "catalog"
  const isProject = scope === "project";

  // Data state
  const [savedSearches, setSavedSearches] = useState<SavedSearchesResponseDto[]>([]);
  const [pageNumber, setPageNumber] = useState(1);
  const [totalCount, setTotalCount] = useState(0);
  const [pageSize, setPageSize] = useState(5);

  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  // UI state
  const [textQuery, setTextQuery] = useState("");
  const [selectedProjectIds, setSelectedProjectIds] = useState<string[]>([]);
  const [expanded, setExpanded] = useState<number | null>(null);
  const [running, setRunning] = useState<number | null>(null);
  const [runDone, setRunDone] = useState<number | null>(null);
  const [filterOpen, setFilterOpen] = useState(false);
  const [appliedFilters, setAppliedFilters] =
    useState<SavedSearchFilterRequest>(EMPTY_FILTERS);

  // Delete state
  const [deleteTarget, setDeleteTarget] = useState<SavedSearchesResponseDto | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);

  const filterRef = useRef<HTMLDivElement>(null);

  // Close filter panel on outside click
  useEffect(() => {
    const handler = (e: MouseEvent) => {
      if (filterRef.current && !filterRef.current.contains(e.target as Node)) {
        setFilterOpen(false);
      }
    };
    document.addEventListener("mousedown", handler);
    return () => document.removeEventListener("mousedown", handler);
  }, []);

  const fetchSearches = useCallback(async (page = pageNumber) => {
    setLoading(true);
    setError(null);
    try {
      const data = await getSavedSearches({ ...appliedFilters, pageNumber: page, pageSize });
      setSavedSearches(data.items);
      setTotalCount(data.totalCount);
    } catch {
      setError(t.translations.FAILED_TO_LOAD_SAVED_SEARCHES);
    } finally {
      setLoading(false);
    }
  }, [appliedFilters, pageSize]);

  // When filters or page size change (but not on initial mount, where the
  // page is already 1): reset to page 1. The fetch itself is driven by the
  // single effect below — three separate effects here previously each ran
  // on mount (every dependency is "new"), firing 3 concurrent fetches for
  // every page load.
  const didMountRef = useRef(false);
  useEffect(() => {
    if (!didMountRef.current) {
      didMountRef.current = true;
      return;
    }
    setPageNumber(1);
  }, [appliedFilters, pageSize]);

  // Fetches once on mount, and again whenever filters, page size, or the
  // current page changes.
  useEffect(() => {
    fetchSearches(pageNumber);
  }, [pageNumber, appliedFilters, pageSize]);

  // Client-side text filter on top of server filters
  const displayed = savedSearches.filter((s) => {
    const q = textQuery.toLowerCase();
    return (
      !q ||
      s.name.toLowerCase().includes(q) ||
      (s.query.textSearch ?? "").toLowerCase().includes(q)
    );
  });

  // Run a saved search → redirect to data catalog
  const handleRun = (search: SavedSearchesResponseDto, e: React.MouseEvent) => {
    e.stopPropagation();
    setRunning(search.id);

    const params = new URLSearchParams();
    if (scope === "org") {
      if (selectedProjectIds.length > 0) {
        selectedProjectIds.forEach((id) => params.append("projectIds", id));
      }
    } else if (scope === "project") {
      if (projectId) {
        params.append("projectIds", projectId.toString());
      }
    } else if (scope === "catalog") {
      catalogProjectIds.forEach((id) => params.append("projectIds", id));
    }
    params.set("savedSearchId", search.id.toString());

    setTimeout(() => {
      setRunning(null);
      setRunDone(search.id);
      router.push(
        `${paths.queryBuilder({ orgId: organization?.organizationId ?? "" })}?${params.toString()}`,
      );
    }, 600);

    setTimeout(() => setRunDone(null), 2500);
  };

  // Open delete confirmation
  const handleDeleteClick = (search: SavedSearchesResponseDto, e: React.MouseEvent) => {
    e.stopPropagation();
    setDeleteError(null);
    setDeleteTarget(search);
  };

  // Confirm deletion
  const handleDeleteConfirm = async () => {
    if (!deleteTarget) return;
    setDeleting(true);
    setDeleteError(null);
    try {
      await deleteSavedSearch(deleteTarget.id);
      // Optimistically remove from local state and adjust totalCount
      setSavedSearches((prev) => prev.filter((s) => s.id !== deleteTarget.id));
      setTotalCount((prev) => prev - 1);
      // If we just emptied the page and there's a previous page, go back
      if (savedSearches.length === 1 && pageNumber > 1) {
        setPageNumber((p) => p - 1);
      } else if (savedSearches.length === 1) {
        // Refetch to ensure fresh data
        fetchSearches(pageNumber);
      }
      // Close any expanded row for the deleted item
      if (expanded === deleteTarget.id) setExpanded(null);
      setDeleteTarget(null);
    } catch {
      setDeleteError(t.translations.FAILED_TO_DELETE_PLEASE_TRY_AGAIN);
    } finally {
      setDeleting(false);
    }
  };

  const mappedProjects = useMemo(
    () => projects.map((p) => ({ id: p.id.toString(), name: p.name })),
    [projects],
  );

  // Active filter count for badge
  const activeFilterCount = Object.entries(appliedFilters).filter(
    ([, v]) => v !== "" && v !== undefined && v !== null,
  ).length;

  // ── Render ──────────────────────────────────────────────────────────────────
  return (
    <>
      {/* Delete confirmation modal (rendered outside card for proper z-index) */}
      {deleteTarget && (
        <DeleteConfirmModal
          searchName={deleteTarget.name}
          onConfirm={handleDeleteConfirm}
          onCancel={() => {
            if (!deleting) setDeleteTarget(null);
          }}
          isDeleting={deleting}
        />
      )}

      <div className={isProject ? EMBEDDED_WIDGET_CLASS : WIDGET_CARD_CLASS}>
        <div className="card-body flex flex-col min-h-0">
          {/* Header */}
          <div className="flex justify-between items-start mb-1">
            <h2 className="text-xl font-semibold text-base-content">
              {t.translations.SAVED_SEARCHES}
            </h2>
            {!isCatalog && (
              <Link
                className="btn btn-secondary btn-sm"
                href={paths.queryBuilder({ orgId: organization?.organizationId ?? "" })}
              >
                {t.translations.VISIT}
              </Link>
            )}
          </div>

          {/* Toolbar */}
          <div className="flex flex-wrap gap-2 items-center mt-3">
            {/* Search input  filter button joined */}
            <div className="flex flex-1 min-w-36">
              <label className="input input-sm input-bordered flex items-center gap-2 flex-1 bg-base-100">
                <MagnifyingGlassIcon className="w-3.5 h-3.5 shrink-0 text-secondary" />
                <input
                  type="text"
                  value={textQuery}
                  onChange={(e) => setTextQuery(e.target.value)}
                  placeholder={t.translations.FIND_SAVED_SEARCHES_BY_NAME}
                  className="grow bg-transparent outline-none text-sm"
                />
              </label>
              <div ref={filterRef} className="relative ml-1">
                <button
                  onClick={() => setFilterOpen((o) => !o)}
                  className={`btn btn-sm gap-1.5 h-full ${activeFilterCount > 0
                      ? "btn-primary btn-outline"
                      : "btn-ghost border border-base-300/50"
                    }`}
                >
                  <FunnelIcon className=" w-3.5 h-3.5" />
                  {t.translations.FILTERS}
                  {activeFilterCount > 0 && (
                    <span className="badge badge-primary badge-sm text-[10px] px-1.5">
                      {activeFilterCount}
                    </span>
                  )}
                </button>

                {filterOpen && (
                  <FilterPanel
                    filters={appliedFilters}
                    onChange={setAppliedFilters}
                    onClose={() => setFilterOpen(false)}
                  />
                )}
              </div>
            </div>

            {/* Project selector — org mode only */}
            {isOrg && (
              <ProjectDropdown
                projects={mappedProjects}
                onSelectionChange={setSelectedProjectIds}
              />
            )}
          </div>

          {/* Active filter chips */}
          {activeFilterCount > 0 && (
            <div className="flex flex-wrap gap-1.5 mt-2">
              {appliedFilters.name && (
                <FilterChip
                  label={`Name: ${appliedFilters.name}`}
                  onRemove={() => setAppliedFilters((f) => ({ ...f, name: "" }))}
                />
              )}
              {appliedFilters.textSearch && (
                <FilterChip
                  label={`Text: "${appliedFilters.textSearch}"`}
                  onRemove={() =>
                    setAppliedFilters((f) => ({ ...f, textSearch: "" }))
                  }
                />
              )}
              {appliedFilters.lastUpdatedAfter && (
                <FilterChip
                  label={`After ${format(new Date(appliedFilters.lastUpdatedAfter), "MMM d, yyyy")}`}
                  onRemove={() =>
                    setAppliedFilters((f) => ({
                      ...f,
                      lastUpdatedAfter: undefined,
                    }))
                  }
                />
              )}
              {appliedFilters.lastUpdatedBefore && (
                <FilterChip
                  label={`Before ${format(new Date(appliedFilters.lastUpdatedBefore), "MMM d, yyyy")}`}
                  onRemove={() =>
                    setAppliedFilters((f) => ({
                      ...f,
                      lastUpdatedBefore: undefined,
                    }))
                  }
                />
              )}
            </div>
          )}

          {/* Delete error toast */}
          {deleteError && (
            <div className="alert alert-error alert-sm mt-2 py-2 text-xs">
              <XMarkIcon className="w-4 h-4 shrink-0" />
              {deleteError}
              <button
                className="ml-auto btn btn-ghost btn-xs"
                onClick={() => setDeleteError(null)}
              >
                {t.translations.DONE}
              </button>
            </div>
          )}

          {/* Content */}
          <div className="mt-3 rounded-lg overflow-y-auto border border-base-300/50 flex-1 min-h-0 max-h-[420px]">
            {/* Loading */}
            {loading && (
              <div className="bg-base-100 p-8 flex justify-center">
                <span className="loading loading-spinner loading-sm text-primary" />
              </div>
            )}

            {/* Error */}
            {!loading && error && (
              <div className="bg-base-100 p-6 text-center">
                <p className="text-sm text-error">{error}</p>
                <button
                  onClick={() => fetchSearches(pageNumber)}
                  className="btn btn-ghost btn-xs mt-2"
                >
                  {t.translations.RETRY}
                </button>
              </div>
            )}

            {/* Empty */}
            {!loading && !error && displayed.length === 0 && (
              <div className="bg-base-100 p-10 text-center">
                <MagnifyingGlassIcon className="w-8 h-8 mx-auto mb-2 text-secondary" />
                <p className="text-sm font-medium text-base-content/50">
                  {t.translations.NO_SAVED_SEARCHES_FOUND}
                </p>
                <p className="text-xs text-base-content/30 mt-1">
                  {t.translations.TRY_ADJUSTING_YOUR_FILTERS_OR_SEARCH_TERM}
                </p>
              </div>
            )}

            {/* Results */}
            {!loading &&
              !error &&
              displayed.map((s, idx) => {
                const isExpanded = expanded === s.id;
                const isRunning = running === s.id;
                const isDone = runDone === s.id;
                const isLast = idx === displayed.length - 1;

                return (
                  <div
                    key={s.id}
                    onClick={() => setExpanded(isExpanded ? null : s.id)}
                    className={`bg-base-100 cursor-pointer transition-colors ${!isLast ? "border-b border-base-300/50" : ""
                      }`}
                  >
                    <div className="flex items-center gap-3 px-4 py-3.5">
                      {/* Icon */}
                      <div className="w-8 h-8 rounded-lg flex items-center justify-center shrink-0">
                        <MagnifyingGlassIcon className="w-4 h-4 text-secondary" />
                      </div>

                      {/* Name  meta */}
                      <div className="flex-1 min-w-0">
                        <p className="text-sm font-medium text-base-content truncate">
                          {s.name}
                        </p>
                        <div className="flex items-center flex-wrap gap-1.5 mt-0.5">
                          <span className="text-xs text-base-content/40">
                            {s.query.filter?.length ?? 0} filter
                            {(s.query.filter?.length ?? 0) !== 1 ? "s" : ""}
                          </span>
                          {s.query.textSearch && (
                            <>
                              <span className="text-base-content/20">·</span>
                              <span className="text-xs text-base-content/40">
                                {t.translations.TEXT_SEARCH}
                              </span>
                            </>
                          )}
                          <span className="text-base-content/20">·</span>
                          <span className="text-xs text-base-content/40">
                            {t.translations.UPDATED}{" "}
                            {formatDistanceToNow(new Date(s.lastUpdatedAt), {
                              addSuffix: true,
                            })}
                          </span>
                        </div>
                      </div>

                      {/* Run button  chevron */}
                      <div className="flex items-center gap-2 shrink-0">
                        <button
                          onClick={(e) => handleRun(s, e)}
                          className={`btn btn-xs gap-1 ${isDone
                            ? "btn-success btn-outline"
                            : isRunning
                              ? "btn-ghost btn-disabled"
                              : "btn-secondary"
                            }`}
                        >
                          {isDone ? (
                            <>
                              <CheckIcon className="w-3 h-3" /> {t.translations.DONE}
                            </>
                          ) : isRunning ? (
                            <>
                              <span className="loading loading-spinner loading-xs" />{" "}
                              {t.translations.RUNNING}
                            </>
                          ) : (
                            <>
                              <PlayIcon className="w-3 h-3" /> {t.translations.RUN}
                            </>
                          )}
                        </button>

                        <ChevronDownIcon
                          className={`w-6 h-6 text-base-content/30 transition-transform hover:text-base-300 ${isExpanded ? "rotate-180" : ""
                            }`}
                        />
                      </div>
                    </div>

                    {/* Expanded query breakdown */}
                    {isExpanded && s && (
                      <div
                        className="px-4 pb-4 pt-1 pl-[3.75rem] border-t border-dashed border-base-300/50"
                        onClick={(e) => e.stopPropagation()}
                      >
                        <p className="text-[11px] font-semibold text-base-content/30 uppercase tracking-wider mb-2">
                          {t.translations.QUERY_BREAKDOWN}
                        </p>
                        <QueryBreakdown query={s} />
                        <div className="flex justify-end">
                          <button
                            onClick={(e) => handleDeleteClick(s, e)}
                            className="flex text-xs transition-colors gap-1.5 hover:text-error hover:underline cursor-pointer"
                          >
                            <TrashIcon className="w-3.5 h-3.5" />
                            {t.translations.DELETE_SAVED_SEARCH}
                          </button>
                        </div>
                      </div>
                    )}
                  </div>
                );
              })}
          </div>

        </div>
        {/* Footer */}
        {!loading && !error && (
          <div className="p-4">
            <PaginationControls
              currentPage={pageNumber}
              pageSize={pageSize}
              totalPages={totalPages}
              pageSizeOptions={[5, 10, 25]}
              onPageChange={setPageNumber}
              onPageSizeChange={(size) => {
                setPageSize(size);
                setPageNumber(1);
              }}
            />
          </div>
        )}
      </div>
    </>
  );
}
