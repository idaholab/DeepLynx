"use client";

/**
 * AllRecordsClient — Data Catalog "All Records" page
 *
 * This is the primary client component for the cross-project record browser.
 * It is responsible for:
 *  1. Keeping project/search/filter/page state in sync with the UI.
 *  2. Sending that state to the advanced paginated records endpoint.
 *  3. Rendering the single page of records returned by the API.
 *
 * Record filtering and pagination are intentionally server-side. tableData is
 * only the current API page, not a full in-memory catalog result set.
 */

import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { matchPath, useLocation, useParams } from "react-router-dom";

import SearchBar from "@/shared/components/SearchBar";
import { RecordTableRow } from "@/shared/types/types";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import {
  getSearchSuggestions,
  queryBuilder,
  queryBuilderCount,
} from "@/shared/api/queryServices";
import { searchOrganizationRecords } from "@/shared/api/recordServices";
import { mapSearchRecordToQueryRecord } from "./mapSearchRecordToQueryRecord";
import { getAllTagsOrg } from "@/shared/api/tagServices";
import {
  PaginatedResponse,
  QueryRecordViewResponseDto,
} from "@/shared/types/responseDTOs";
import ProjectDropdown from "@/shared/components/ProjectDropdown";
import { PATTERNS } from "@/core/router/paths";
import {
  loadSearchViewState,
  resolveHistoryKey,
  restorableProjectSelection,
  saveSearchViewState,
  type SearchViewState,
} from "./searchViewState";

/** Delay before writing a snapshot, so typing in a facet search box isn't one write per key. */
const VIEW_STATE_SAVE_DELAY_MS = 300;
import { useLanguage } from "@/core/providers/Language";
import { ArchiveBoxIcon, DocumentTextIcon } from "@heroicons/react/24/outline";
import PaginationControls from "@/shared/components/PaginationControls";
import { formatTotalCount } from "@/shared/utils/formatTotalCount";

import ActiveFiltersBar from "./components/ActiveFiltersBar";
import FilterSidebar, { RecordStatusFilter } from "./components/FilterSidebar";
import RecordCard from "./components/RecordCard";
import ManageTagsCard from "./components/ManageTagsCard";
import { parseRecordTags } from "./components/utils";

import {
  bulkAttachTagsToRecords,
  bulkUnattachTagsFromRecords,
} from "@/shared/api/recordServices";
import Skeleton from "react-loading-skeleton";
import { CustomQueryRequestDto } from "@/shared/types/requestDTOs";
import { getAllClassesOrg, getClassNamesOrg } from "@/shared/api/classServices";
import { useRecentSearches } from "@/shared/hooks/useRecentSearches";

/* ─── Autocomplete settings ──────────────────────────────────────────────── */

const SUGGESTION_MIN_CHARS = 2;
const SUGGESTION_DEBOUNCE_MS = 150;
const SUGGESTION_LIMIT = 8;

type BuildRecordQueryFiltersParams = {
  statusFilter: RecordStatusFilter;
  selectedClassFilters: string[];
  selectedTagFilters: string[];
  selectedUpdatedByFilters: string[];
};

function appendQueryGroup(
  filters: CustomQueryRequestDto[],
  filterName: string,
  values: string[],
  operator: string = "=",
) {
  values
    .map((value) => value.trim())
    .filter(Boolean)
    .forEach((value, index) => {
      filters.push({
        connector: filters.length === 0 ? "" : index === 0 ? "AND" : "OR",
        filter: filterName,
        operator,
        value,
      });
    });
}

function buildRecordQueryFilters({
  statusFilter,
  selectedClassFilters,
  selectedTagFilters,
  selectedUpdatedByFilters,
}: BuildRecordQueryFiltersParams): CustomQueryRequestDto[] {
  const filters: CustomQueryRequestDto[] = [];

  if (statusFilter !== "all") {
    filters.push({
      connector: "",
      filter: "is_archived",
      operator: "=",
      value: statusFilter === "archived" ? "true" : "false",
    });
  }

  appendQueryGroup(filters, "class_name", selectedClassFilters);
  appendQueryGroup(filters, "tags", selectedTagFilters);
  appendQueryGroup(filters, "last_updated_by", selectedUpdatedByFilters);

  return filters;
}
type OpenSearchFilterParams = {
  statusFilter: RecordStatusFilter;
  selectedClassFilters: string[];
  selectedTagFilters: string[];
  selectedUpdatedByFilters: string[];
  availableClasses: Array<{ id: number; name: string }>;
  availableTags: Array<{ id: number; name: string }>;
};

/**
 * Translates the facet selections into OpenSearch filters. Returns null when any
 * selection cannot be expressed there (archived-only, "updated by", or a class/tag
 * name that has not resolved to ids yet), so the caller falls back to the Postgres query.
 */
function buildOpenSearchFilters({
  statusFilter,
  selectedClassFilters,
  selectedTagFilters,
  selectedUpdatedByFilters,
  availableClasses,
  availableTags,
}: OpenSearchFilterParams) {
  if (statusFilter === "archived" || selectedUpdatedByFilters.length > 0) {
    return null;
  }

  const resolveIds = (
    names: string[],
    options: Array<{ id: number; name: string }>,
  ) => {
    const ids: number[] = [];
    for (const name of names) {
      const matches = options.filter((option) => option.name === name);
      if (matches.length === 0) return null;
      ids.push(...matches.map((option) => option.id));
    }
    return ids;
  };

  const classIds = resolveIds(selectedClassFilters, availableClasses);
  const tagIds = resolveIds(selectedTagFilters, availableTags);
  if (!classIds || !tagIds) return null;

  return {
    classIds,
    tagIds,
    includeArchived: statusFilter === "all",
  };
}

const RECORD_STATUS_FILTERS: readonly string[] = ["all", "active", "archived"];

function isRecordStatusFilter(value: unknown): value is RecordStatusFilter {
  return typeof value === "string" && RECORD_STATUS_FILTERS.includes(value);
}

/* ─── Types ──────────────────────────────────────────────────────────────── */

type Props = {
  /** All projects the user has access to in this organisation. */
  initialProjects: { id: string; name: string }[];
  /** Project IDs pre-selected from the URL query string on the server. */
  initialSelectedProjects: string[];
  /** Search term pre-populated from the URL query string on the server. */
  initialSearchTerm: string;
};

/**
 * Represents how a tag applies across the currently selected records.
 *
 * checked - Every selected record already has the tag, or the tag is pending attach
 * unchecked - No selected records have the tag, or the tag is pending unattach
 * indeterminate - Only some selected records currently have the tag
 */
type BulkTagState = "checked" | "unchecked" | "indeterminate";

/**
 * Tag returned for the current project scope.
 *
 * projectId is null for organization-level tags.
 * projectId is set when the tag belongs to a specific project.
 */
type AvailableTag = {
  id: number;
  name: string;
  projectId: number | null;
};

/* ─── Component ──────────────────────────────────────────────────────────── */

export default function DataCatalogClient({
  initialProjects,
  initialSelectedProjects,
  initialSearchTerm,
}: Props) {
  const { t } = useLanguage();
  const router = useRouter();
  const pathname = usePathname();
  const searchParams = useSearchParams();

  const { hasLoaded } = useProjectSession();
  const { organization } = useOrganizationSession();

  // Projects list is fixed for the lifetime of this page; no setter needed.
  const [projects] = useState(initialProjects);

  /**
   * Back/Forward restoration. Each browser history entry of this page keeps a
   * snapshot (searchViewState.ts); returning to that entry restores it instead
   * of re-deriving the page from the URL, so the user sees exactly what they
   * left. A new visit has no snapshot and starts from the URL as before.
   * Read once on mount: useState initialisers below consume it.
   */
  const location = useLocation();
  const { orgId: routeOrgId = "" } = useParams<{ orgId?: string }>();
  // Stable per history entry; resolving it may write an id into
  // history.state (first entry of a tab), so only do that when the key changes.
  const historyKey = useMemo(() => resolveHistoryKey(location.key), [location.key]);
  const [restored] = useState<SearchViewState | null>(() => {
    const saved = loadSearchViewState(historyKey, routeOrgId);
    if (!saved) return null;
    if (saved.allProjects) return { ...saved, selectedProjects: [] };
    const selection = restorableProjectSelection(saved.selectedProjects, initialProjects);
    // Every saved project was archived or lost access: fall back to the URL.
    if (selection.length === 0) return null;
    return { ...saved, selectedProjects: selection };
  });
  // ProjectDropdown shows "All your projects" when given no default.
  const restoredCoversAllProjects =
    !!restored &&
    (restored.allProjects || restored.selectedProjects.length >= initialProjects.length);
  const dropdownDefaultSelected = restored
    ? restoredCoversAllProjects
      ? undefined
      : restored.selectedProjects
    : initialSelectedProjects.length
      ? initialSelectedProjects
      : undefined;

  // A restored "all projects" uses the dropdown's own id order, so its first
  // emission matches and doesn't count as a scope change (which resets to page 1).
  const [selectedProjects, setSelectedProjects] = useState<string[]>(
    restored
      ? restoredCoversAllProjects
        ? initialProjects.map((p) => String(p.id))
        : restored.selectedProjects
      : initialSelectedProjects,
  );
  // ProjectDropdown emits [] once on mount, before its default selection is
  // applied (a deliberate clear becomes "ALL", never []). Passing that through
  // would look like a scope change and reset a restored page to 1.
  const handleProjectSelectionChange = useCallback((next: string[]) => {
    if (next.length === 0) return;
    setSelectedProjects(next);
  }, []);

  // tableData is the current page returned by the server-side paginated query.
  const [tableData, setTableData] = useState<RecordTableRow[]>([]);

  // searchTerm is the live value of the search input field.
  const [searchTerm, setSearchTerm] = useState(restored ? "" : (initialSearchTerm ?? ""));
  const [suggestions, setSuggestions] = useState<string[]>([]);
  const [isLoadingSuggestions, setIsLoadingSuggestions] = useState(false);
  const suggestionRequestIdRef = useRef(0);
  const {
    recentSearches,
    addRecentSearch,
    removeRecentSearch,
    clearRecentSearches,
  } = useRecentSearches(organization?.organizationId);

  // loading determines if the records are loading
  const [loading, setLoading] = useState(false);
  // Set once the first records fetch has finished (with or without rows).
  const [hasFetchedRecords, setHasFetchedRecords] = useState(false);

  // render helper for loading skeleton
  const times = (n: number) => Array.from({ length: n }, (_, i) => i);

  /**
   * activeFilters is the list of submitted search terms that are currently
   * active. Each filter has a stable numeric id so it can be removed by id
   * without relying on array index or string equality.
   */
  const [activeFilters, setActiveFilters] = useState<
    Array<{ id: number; term: string }>
  >(restored?.activeFilters ?? []);
  const [nextFilterId, setNextFilterId] = useState(restored?.nextFilterId ?? 1);

  const [currentPage, setCurrentPage] = useState(restored?.currentPage ?? 1);
  const [pageSize, setPageSize] = useState(restored?.pageSize ?? 10);
  const [totalCount, setTotalCount] = useState(0);
  const [totalCountIsApproximate, setTotalCountIsApproximate] = useState(false);
  const [serverTotalPages, setServerTotalPages] = useState(restored?.totalPages ?? 1);

  // Facet filter state — all local, no API calls.
  const [selectedClassFilters, setSelectedClassFilters] = useState<string[]>(
    restored?.selectedClassFilters ?? [],
  );
  const [selectedTagFilters, setSelectedTagFilters] = useState<string[]>(
    restored?.selectedTagFilters ?? [],
  );
  const [selectedUpdatedByFilters, setSelectedUpdatedByFilters] = useState<
    string[]
  >(restored?.selectedUpdatedByFilters ?? []);
  const [statusFilter, setStatusFilter] = useState<RecordStatusFilter>(
    isRecordStatusFilter(restored?.statusFilter) ? restored.statusFilter : "all",
  );

  // Local search queries inside the facet sidebar (filter the list of options,
  // not the records themselves).
  const [classFacetQuery, setClassFacetQuery] = useState(restored?.classFacetQuery ?? "");
  const [tagFacetQuery, setTagFacetQuery] = useState(restored?.tagFacetQuery ?? "");

  /**
   * Bulk tag management state.
   *
   * selectedRecordKeys stores selected records as `${projectId}-${recordId}`, so selections remain unique.
   *
   * tagsToAttach and tagsToUnattach store pending tag IDs only. Actual API call happens when the user clicks apply.
   */
  const [selectedRecordKeys, setSelectedRecordKeys] = useState<string[]>([]);
  const [tagsToAttach, setTagsToAttach] = useState<number[]>([]);
  const [tagsToUnattach, setTagsToUnattach] = useState<number[]>([]);
  const [bulkTagQuery, setBulkTagQuery] = useState("");
  const [isApplyingBulkTags, setIsApplyingBulkTags] = useState(false);
  const [isBulkMode, setIsBulkMode] = useState(false);
  const [availableTags, setAvailableTags] = useState<AvailableTag[]>([]);
  const [availableClasses, setAvailableClasses] = useState<
    Array<{ id: number; name: string }>
  >([]);
  const [availableClassNames, setAvailableClassNames] = useState<string[]>([]);

  /**
   * Guard ref that prevents the initial URL search term from being re-submitted
   * every time the component re-renders. We use a ref (not state) so that
   * storing the applied term does not itself trigger a re-render.
   * A restored snapshot already holds the URL's ?search= term (or the user
   * removed it), so it must not be re-applied on top.
   */
  const initialSearchAppliedRef = useRef<string | null>(restored ? initialSearchTerm : null);
  const [isInitialSearchPending, setIsInitialSearchPending] = useState(
    !restored && !!initialSearchTerm,
  );

  // Pre-compute lowercase search terms once for use in getHighlightedContent
  // across all record cards, avoiding repeated toLowerCase calls per field.
  const activeSearchTerms = useMemo(
    () => activeFilters.map((f) => f.term.toLowerCase()),
    [activeFilters],
  );

  /**
   * Join selected project IDs into a single string token for use as a
   * useEffect dependency. Arrays fail referential equality even when their
   * contents haven't changed, so using the raw array would trigger the effect
   * on every render. The joined string is stable across renders when the
   * selection hasn't actually changed.
   */
  const selectedProjectsToken = useMemo(
    () => selectedProjects.join("|"),
    [selectedProjects],
  );

  const submittedSearchText = useMemo(
    () =>
      activeFilters
        .map((filter) => filter.term)
        .join(" ")
        .trim(),
    [activeFilters],
  );

  const recordsQueryToken = useMemo(
    () =>
      JSON.stringify({
        selectedProjectsToken,
        submittedSearchText,
        selectedClassFilters,
        selectedTagFilters,
        selectedUpdatedByFilters,
        statusFilter,
        pageSize,
      }),
    [
      selectedProjectsToken,
      submittedSearchText,
      selectedClassFilters,
      selectedTagFilters,
      selectedUpdatedByFilters,
      statusFilter,
      pageSize,
    ],
  );

  /**
   * Builds a unique selection key for records across multiple projects.
   */
  const getRecordKey = useCallback((record: RecordTableRow) => {
    return `${record.projectId}-${record.id}`;
  }, []);

  /**
   * Resolve the effective project IDs to fetch records for.
   * ProjectDropdown emits "ALL" as a sentinel when the user selects all
   * projects, and an empty array when nothing is explicitly chosen — both
   * cases should be treated as "fetch from all projects".
   */
  const effectiveProjectIds = useMemo(() => {
    const allIds = projects.map((p) => String(p.id));
    if (
      selectedProjects.length === 0 ||
      selectedProjects.includes("ALL") ||
      selectedProjects.length === projects.length
    ) {
      return allIds;
    }
    return selectedProjects.map(String);
  }, [projects, selectedProjects]);

  const transformRecord = useCallback(
    (record: QueryRecordViewResponseDto): RecordTableRow => ({
      ...record,
      id: record.id || 0,
      name: record.name,
      description: record.description ?? undefined,
      uri: record.uri ?? undefined,
      properties:
        typeof record.properties === "string"
          ? record.properties
          : JSON.stringify(record.properties),
      originalId: record.originalId ?? undefined,
      classId: record.classId ?? undefined,
      className: record.className ?? undefined,
      dataSourceId: record.dataSourceId ?? undefined,
      dataSourceName: record.dataSourceName ?? "",
      projectId: record.projectId ?? undefined,
      projectName:
        record.projectName ??
        projects.find((p) => Number(p.id) === record.projectId)?.name ??
        "",
      tags:
        typeof record.tags === "string"
          ? record.tags
          : JSON.stringify(record.tags),
      labels:
        typeof record.labels === "string"
          ? record.labels
          : JSON.stringify(record.labels),
      lastUpdatedAt: record.lastUpdatedAt || "",
      lastUpdatedBy: record.lastUpdatedBy ?? undefined,
      isArchived: record.isArchived || false,
      fileType: record.fileType ?? "",
      fileSize: record.fileSize ?? undefined,
      archivedAt: record.isArchived ? (record.lastUpdatedAt ?? null) : null,
      timeseries: undefined,
      select: false,
      associatedRecords: undefined,
    }),
    [projects],
  );

  const requestIdRef = useRef(0);
  /** Exact total for the last filter set that finished counting, so paging doesn't show "1,000+" again. */
  const exactCountRef = useRef<{ key: string; count: number } | null>(null);

  // Read through refs so the metadata loading in doesn't change fetchRecordsPage's
  // identity and re-trigger the fetch effect.
  const availableClassesRef = useRef(availableClasses);
  availableClassesRef.current = availableClasses;
  const availableTagsRef = useRef(availableTags);
  availableTagsRef.current = availableTags;

  /**
   * Fetches a single page using server-side project, text search, facet filter,
   * and pagination state.
   */
  const fetchRecordsPage = useCallback(
    async (pageNumber = currentPage) => {
      if (!organization?.organizationId) return;

      const requestId = requestIdRef.current + 1;
      requestIdRef.current = requestId;
      setLoading(true);

      const idsNum = effectiveProjectIds.map(Number).filter(Number.isFinite);
      const queryFilters = buildRecordQueryFilters({
        statusFilter,
        selectedClassFilters,
        selectedTagFilters,
        selectedUpdatedByFilters,
      });

      if (idsNum.length === 0) {
        setTableData([]);
        setTotalCount(0);
        setTotalCountIsApproximate(false);
        setServerTotalPages(1);
        setLoading(false);
        setHasFetchedRecords(true);
        return;
      }

      try {
        const organizationId = Number(organization.organizationId);
        // Browsing without search text stays on Postgres so the page doesn't depend on the index.
        const openSearchFilters = submittedSearchText
          ? buildOpenSearchFilters({
              statusFilter,
              selectedClassFilters,
              selectedTagFilters,
              selectedUpdatedByFilters,
              availableClasses: availableClassesRef.current,
              availableTags: availableTagsRef.current,
            })
          : null;

        let result: PaginatedResponse<QueryRecordViewResponseDto> | null = null;
        if (openSearchFilters) {
          try {
            const searchResult = await searchOrganizationRecords(
              organizationId,
              {
                userQuery: submittedSearchText,
                projectIds: idsNum,
                ...openSearchFilters,
              },
              { pageNumber, pageSize },
            );
            result = {
              ...searchResult.results,
              items: searchResult.results.items.map(
                mapSearchRecordToQueryRecord,
              ),
            };
          } catch (searchError) {
            console.warn(
              "OpenSearch record search failed; falling back to the query endpoint:",
              searchError,
            );
          }
        }

        result ??= await queryBuilder(
          organizationId,
          queryFilters,
          idsNum,
          submittedSearchText || null,
          pageNumber,
          pageSize,
        );

        if (requestId !== requestIdRef.current) return;

        setTableData(result.items.map(transformRecord));
        setCurrentPage(result.pageNumber);
        setTotalCount(result.totalCount);
        setTotalCountIsApproximate(result.totalCountIsApproximate ?? false);
        setServerTotalPages(Math.max(1, result.totalPages));

        if (result.totalCountIsApproximate) {
          const countKey = JSON.stringify([
            Number(organization.organizationId),
            queryFilters,
            idsNum,
            submittedSearchText || null,
          ]);
          const applyExactCount = (exact: number) => {
            setTotalCount(exact);
            setTotalCountIsApproximate(false);
            setServerTotalPages(
              Math.max(1, Math.ceil(exact / result.pageSize)),
            );
          };

          const cached = exactCountRef.current;
          if (cached?.key === countKey) {
            applyExactCount(cached.count);
          } else {
            // Not awaited: the page is already shown. Dropped if the user changed page or filters meanwhile.
            void queryBuilderCount(
              Number(organization.organizationId),
              queryFilters,
              idsNum,
              submittedSearchText || null,
            )
              .then((count) => {
                if (!count.isExact) return;
                exactCountRef.current = { key: countKey, count: count.totalCount };
                if (requestId !== requestIdRef.current) return;
                applyExactCount(count.totalCount);
              })
              .catch((error) => {
                console.error("Failed to fetch exact record count:", error);
              });
          }
        }
      } catch (error) {
        if (requestId !== requestIdRef.current) return;

        console.error("Failed to fetch records page:", error);
        setTableData([]);
        setTotalCount(0);
        setServerTotalPages(1);
      } finally {
        if (requestId === requestIdRef.current) {
          setLoading(false);
          setHasFetchedRecords(true);
        }
      }
    },
    [
      currentPage,
      effectiveProjectIds,
      organization?.organizationId,
      pageSize,
      selectedClassFilters,
      selectedTagFilters,
      selectedUpdatedByFilters,
      statusFilter,
      submittedSearchText,
      transformRecord,
    ],
  );

  /**
   * Removes the `search` query parameter from the URL so that a page refresh
   * or back-navigation does not re-apply a search term the user has cleared.
   */
  const clearSearchQueryFromUrl = useCallback(() => {
    const params = new URLSearchParams(searchParams?.toString());
    params.delete("search");
    const nextUrl = params.toString() ? `${pathname}?${params}` : pathname;
    router.replace(nextUrl);
  }, [pathname, router, searchParams]);

  /** Clears all search filters and re-fetches the full browse result set. */
  const clearAllFilters = useCallback(() => {
    setActiveFilters([]);
    setSearchTerm("");
    setCurrentPage(1);
    clearSearchQueryFromUrl();
  }, [clearSearchQueryFromUrl]);

  /**
   * Removes a single search filter by id, re-runs the search with the
   * remaining terms, and clears the URL search param if no terms are left.
   */
  const handleRemoveFilter = useCallback(
    (id: number) => {
      const nextFilters = activeFilters.filter((f) => f.id !== id);

      setActiveFilters(nextFilters);

      if (nextFilters.length === 0) {
        setSearchTerm("");
        clearSearchQueryFromUrl();
      }
      setCurrentPage(1);
    },
    [activeFilters, clearSearchQueryFromUrl],
  );

  /**
   * Adds a new search term to activeFilters and fires the combined search.
   * Duplicate terms (case-insensitive) are silently ignored to avoid
   * redundant API calls and confusing duplicate badges in the UI.
   */
  const handleSearch = useCallback(
    async (value: string) => {
      const trimmed = value.trim();
      if (!trimmed) return;

      addRecentSearch(trimmed);

      if (
        activeFilters.some(
          (filter) => filter.term.toLowerCase() === trimmed.toLowerCase(),
        )
      ) return;

      const newFilter = { id: nextFilterId, term: trimmed };
      const nextFilters = [...activeFilters, newFilter];

      setActiveFilters(nextFilters);
      setNextFilterId((n) => n + 1);
      setSearchTerm("");
      setCurrentPage(1);
    },
    [activeFilters, addRecentSearch, nextFilterId],
  );

  useEffect(() => {
    const trimmed = searchTerm.trim();

    if (
      !organization?.organizationId ||
      trimmed.length < SUGGESTION_MIN_CHARS
    ) {
      setSuggestions([]);
      setIsLoadingSuggestions(false);
      return;
    }

    const requestId = suggestionRequestIdRef.current + 1;
    suggestionRequestIdRef.current = requestId;
    setIsLoadingSuggestions(true);

    const timer = setTimeout(async () => {
      const projectIds = effectiveProjectIds
        .map(Number)
        .filter(Number.isFinite);
      if (projectIds.length === 0) {
        setSuggestions([]);
        if (requestId === suggestionRequestIdRef.current) {
          setIsLoadingSuggestions(false);
        }
        return;
      }

      try {
        const names = await getSearchSuggestions(
          Number(organization.organizationId),
          trimmed,
          projectIds,
        );

        if (requestId !== suggestionRequestIdRef.current) return;

        setSuggestions(
          Array.from(
            new Set(names.filter((name) => name.trim().length > 0)),
          ).slice(0, SUGGESTION_LIMIT),
        );
        setIsLoadingSuggestions(false);
      } catch (error) {
        if (requestId !== suggestionRequestIdRef.current) return;
        console.error("Failed to fetch search suggestions:", error);
        setSuggestions([]);
        setIsLoadingSuggestions(false);
      }
    }, SUGGESTION_DEBOUNCE_MS);

    return () => clearTimeout(timer);
  }, [searchTerm, organization?.organizationId, effectiveProjectIds]);

  /**
   * If the page was loaded with a `?search=` URL parameter (e.g. via a link
   * from another page), run that search once after the session is ready.
   *
   * The ref guard prevents this from re-firing if the component re-renders
   * while hasLoaded or initialSearchTerm are stable.
   */
  useEffect(() => {
    if (!hasLoaded) return;
    if (!initialSearchTerm) {
      setIsInitialSearchPending(false);
      return;
    }
    if (initialSearchAppliedRef.current === initialSearchTerm) return;

    initialSearchAppliedRef.current = initialSearchTerm;
    handleSearch(initialSearchTerm).finally(() => {
      setIsInitialSearchPending(false);
    });
  }, [hasLoaded, initialSearchTerm, handleSearch]);

  const lastRecordsQueryTokenRef = useRef(recordsQueryToken);

  /** Fetch records whenever server-side query state changes. */
  useEffect(() => {
    if (!hasLoaded) return;
    if (isInitialSearchPending) return;

    if (lastRecordsQueryTokenRef.current !== recordsQueryToken) {
      lastRecordsQueryTokenRef.current = recordsQueryToken;
      if (currentPage !== 1) {
        setCurrentPage(1);
        return;
      }
    }

    fetchRecordsPage().catch((e: unknown) => {
      console.error("Fetch records page failed:", e);
    });
  }, [
    hasLoaded,
    currentPage,
    recordsQueryToken,
    fetchRecordsPage,
    isInitialSearchPending,
  ]);

  /** Fetches class/tag metadata available to the current project scope. */
  useEffect(() => {
    if (!hasLoaded) return;
    if (!organization?.organizationId) return;

    let cancelled = false;
    const organizationId = Number(organization.organizationId);
    const projectIds = effectiveProjectIds.map(Number).filter(Number.isFinite);

    // Independent requests: run them in parallel and show each list as soon as it arrives.
    // The sidebar only needs distinct names, so it uses the small names endpoint.
    getClassNamesOrg(organizationId, projectIds, true)
      .then((names) => {
        if (cancelled) return;
        setAvailableClassNames(names.filter(Boolean));
      })
      .catch((error) => {
        console.error("Failed to fetch classes:", error);
      });

    // Class ids are only needed to build OpenSearch filters; until they arrive the
    // search falls back to the Postgres query.
    getAllClassesOrg(organizationId, projectIds, true, 1, -1, false)
      .then(({ items }) => {
        if (cancelled) return;
        setAvailableClasses(items.map((item) => ({ id: item.id, name: item.name })));
      })
      .catch((error) => {
        console.error("Failed to fetch class ids:", error);
      });

    getAllTagsOrg(organizationId, projectIds, true)
      .then((tags) => {
        if (cancelled) return;
        setAvailableTags(
          tags.items.map((tag) => ({
            id: tag.id,
            name: tag.name,
            projectId: tag.projectId ?? null,
          })),
        );
      })
      .catch((error) => {
        console.error("Failed to fetch tags:", error);
      });

    return () => {
      cancelled = true;
    };
  }, [hasLoaded, organization?.organizationId, selectedProjectsToken]);

  /** Bridge between the SearchBar's onSubmit callback shape and handleSearch. */
  const handleSubmit = useCallback(
    async ({ query }: { query: string }) => {
      try {
        await handleSearch(query);
      } catch (error) {
        console.error("Failed to send query", error);
      }
    },
    [handleSearch],
  );

  const handleSuggestionSelect = useCallback(
    (suggestion: string) => {
      setSuggestions([]);
      handleSearch(suggestion).catch((error) => {
        console.error("Failed to run suggested search", error);
      });
    },
    [handleSearch],
  );

  const handleRecentSearchSelect = useCallback(
    (term: string) => {
      handleSearch(term).catch((error) =>
        console.error("Failed to run recent search:", error),
      );
    },
    [handleSearch],
  );

  /* ─── Derived data ──────────────────────────────────────────────────────── */

  const compareByName = (a: string, b: string) =>
    a.localeCompare(b, undefined, { numeric: true, sensitivity: "base" });

  const classFacetOptions = useMemo(
    () =>
      [...availableClassNames].sort(compareByName).map((label) => ({ label })),
    [availableClassNames],
  );

  const tagFacetOptions = useMemo(
    () =>
      Array.from(new Set(availableTags.map((tag) => tag.name).filter(Boolean)))
        .sort(compareByName)
        .map((label) => ({ label })),
    [availableTags],
  );

  // Filter and cap the facet option lists based on the sidebar search queries.
  const filteredClassFacetOptions = useMemo(
    () =>
      classFacetOptions.filter((option) =>
        option.label.toLowerCase().includes(classFacetQuery.toLowerCase()),
      ),
    [classFacetOptions, classFacetQuery],
  );

  const filteredTagFacetOptions = useMemo(
    () =>
      tagFacetOptions.filter((option) =>
        option.label.toLowerCase().includes(tagFacetQuery.toLowerCase()),
      ),
    [tagFacetOptions, tagFacetQuery],
  );

  /* ─── Pagination ────────────────────────────────────────────────────────── */

  const totalPages = serverTotalPages;
  const currentRecords = tableData;
  const selectedRecords = useMemo(() => {
    const selected = new Set(selectedRecordKeys);

    return tableData.filter((record) => selected.has(getRecordKey(record)));
  }, [getRecordKey, tableData, selectedRecordKeys]);
  const visibleAvailableTags = useMemo(() => {
    if (effectiveProjectIds.length === 1) {
      const projectId = Number(effectiveProjectIds[0]);

      return availableTags.filter(
        (tag) => tag.projectId === null || tag.projectId === projectId,
      );
    }
    return availableTags.filter((tag) => tag.projectId === null);
  }, [availableTags, effectiveProjectIds]);
  const selectedRecordCount = selectedRecords.length;
  const hasPendingBulkTagChanges =
    tagsToAttach.length > 0 || tagsToUnattach.length > 0;
  const pageStart = totalCount === 0 ? 0 : (currentPage - 1) * pageSize + 1;
  const pageEnd = totalCountIsApproximate
    ? pageStart + tableData.length - 1
    : Math.min(currentPage * pageSize, totalCount);
  const totalCountLabel = formatTotalCount(totalCount, totalCountIsApproximate);

  // Total number of active facet selections, used to show/hide the "Clear" button.
  const activeFacetCount =
    selectedClassFilters.length +
    selectedTagFilters.length +
    selectedUpdatedByFilters.length +
    (statusFilter === "all" ? 0 : 1);

  /* ─── Filter toggle handlers ────────────────────────────────────────────── */

  const toggleClassFilter = useCallback((value: string) => {
    setSelectedClassFilters((prev) =>
      prev.includes(value)
        ? prev.filter((item) => item !== value)
        : [...prev, value],
    );
  }, []);

  const toggleTagFilter = useCallback((value: string) => {
    setSelectedTagFilters((prev) =>
      prev.includes(value)
        ? prev.filter((item) => item !== value)
        : [...prev, value],
    );
  }, []);

  const toggleRecordSelection = useCallback(
    (record: RecordTableRow) => {
      const recordKey = getRecordKey(record);

      setSelectedRecordKeys((prev) =>
        prev.includes(recordKey)
          ? prev.filter((item) => item !== recordKey)
          : [...prev, recordKey],
      );
    },
    [getRecordKey],
  );

  /**
   * Calculates the visual checkbox state for a tag across selected records.
   *
   * Checked tags are marked for unattach. Unchecked or indeterminate tags are
   * marked for attach so all selected records will receive the tag on Apply.
   */
  const getBulkTagState = useCallback(
    (tag: AvailableTag): BulkTagState => {
      if (!tag || selectedRecords.length === 0) {
        return "unchecked";
      }

      if (tagsToAttach.includes(tag.id)) {
        return "checked";
      }

      if (tagsToUnattach.includes(tag.id)) {
        return "unchecked";
      }

      const matchingCount = selectedRecords.filter((record) => {
        const tags = parseRecordTags(record.tags);

        return tags.includes(tag.name);
      }).length;

      if (matchingCount === 0) {
        return "unchecked";
      }

      if (matchingCount === selectedRecords.length) {
        return "checked";
      }

      return "indeterminate";
    },
    [selectedRecords, tagsToAttach, tagsToUnattach],
  );

  /**
   * Tracks pending bulk tag changes.
   *
   * Pending attach/unattach changes are checked first so the UI immediately
   * reflects what will happen on apply, even before the records are refreshed.
   */
  const toggleBulkTag = useCallback(
    (tag: AvailableTag) => {
      const state = getBulkTagState(tag);

      if (state === "checked") {
        setTagsToAttach((prev) => prev.filter((id) => id !== tag.id));

        setTagsToUnattach((prev) =>
          prev.includes(tag.id) ? prev : [...prev, tag.id],
        );
      } else {
        setTagsToUnattach((prev) => prev.filter((id) => id !== tag.id));

        setTagsToAttach((prev) =>
          prev.includes(tag.id) ? prev : [...prev, tag.id],
        );
      }
    },
    [getBulkTagState],
  );

  const handleCancelBulkTags = useCallback(() => {
    setIsBulkMode(false);
    setSelectedRecordKeys([]);
    setTagsToAttach([]);
    setTagsToUnattach([]);
    setBulkTagQuery("");
  }, []);

  const handleApplyBulkTags = useCallback(async () => {
    if (selectedRecords.length === 0) return;
    if (!hasPendingBulkTagChanges) return;
    if (!organization?.organizationId) return;

    setIsApplyingBulkTags(true);

    const organizationId = Number(organization.organizationId);

    try {
      const recordsByProject = new Map<number, RecordTableRow[]>();

      // Bulk record-tag APIs are project-scoped, so selected records must be grouped by projectId.
      selectedRecords.forEach((record) => {
        if (record.projectId === undefined) return;

        const projectId = Number(record.projectId);
        const records = recordsByProject.get(projectId) ?? [];

        records.push(record);
        recordsByProject.set(projectId, records);
      });

      await Promise.all(
        Array.from(recordsByProject.entries()).flatMap(
          ([projectId, records]) => {
            const requests: Promise<unknown>[] = [];

            // API expects one record/tag pair per operation, using keys.
            const attachDtos = records.flatMap((record) =>
              tagsToAttach.map((tagId) => ({
                record_id: Number(record.id),
                tag_id: tagId,
              })),
            );

            const unattachDtos = records.flatMap((record) =>
              tagsToUnattach.map((tagId) => ({
                record_id: Number(record.id),
                tag_id: tagId,
              })),
            );

            if (attachDtos.length > 0) {
              requests.push(
                bulkAttachTagsToRecords(organizationId, projectId, attachDtos),
              );
            }

            if (unattachDtos.length > 0) {
              requests.push(
                bulkUnattachTagsFromRecords(
                  organizationId,
                  projectId,
                  unattachDtos,
                ),
              );
            }

            return requests;
          },
        ),
      );

      exactCountRef.current = null;
      await fetchRecordsPage();

      // Only clear selection and staged changes after every API request succeeds.
      handleCancelBulkTags();
    } catch (error) {
      console.error("Failed to apply bulk tag changes:", error);
    } finally {
      setIsApplyingBulkTags(false);
    }
  }, [
    fetchRecordsPage,
    handleCancelBulkTags,
    hasPendingBulkTagChanges,
    organization?.organizationId,
    selectedRecords,
    tagsToAttach,
    tagsToUnattach,
  ]);

  /** Resets all facet filters and clears both sidebar search inputs. */
  const clearFacetFilters = useCallback(() => {
    setSelectedClassFilters([]);
    setSelectedTagFilters([]);
    setSelectedUpdatedByFilters([]);
    setStatusFilter("all");
    setClassFacetQuery("");
    setTagFacetQuery("");
  }, []);

  const clearAllSearchCriteria = useCallback(() => {
    clearAllFilters();
    clearFacetFilters();
  }, [clearAllFilters, clearFacetFilters]);

  /* ─── Back/Forward restoration: save ────────────────────────────────────── */

  // Window scroll position, tracked continuously because by the time this
  // page unmounts the next page may already have changed it.
  const scrollYRef = useRef(restored?.scrollY ?? 0);
  const pendingScrollRestoreRef = useRef<number | null>(restored?.scrollY ?? null);

  // Same "all projects" rule as effectiveProjectIds.
  const isAllProjectsScope =
    selectedProjects.length === 0 ||
    selectedProjects.includes("ALL") ||
    selectedProjects.length === projects.length;

  const viewState = useMemo<SearchViewState>(
    () => ({
      orgId: String(routeOrgId),
      allProjects: isAllProjectsScope,
      selectedProjects: isAllProjectsScope ? [] : selectedProjects,
      activeFilters,
      nextFilterId,
      currentPage,
      pageSize,
      totalPages,
      selectedClassFilters,
      selectedTagFilters,
      selectedUpdatedByFilters,
      statusFilter,
      classFacetQuery,
      tagFacetQuery,
      scrollY: 0,
    }),
    [
      routeOrgId,
      isAllProjectsScope,
      selectedProjects,
      activeFilters,
      nextFilterId,
      currentPage,
      pageSize,
      totalPages,
      selectedClassFilters,
      selectedTagFilters,
      selectedUpdatedByFilters,
      statusFilter,
      classFacetQuery,
      tagFacetQuery,
    ],
  );

  // Latest values for the unmount save, which can't read render state.
  const saveRef = useRef({ key: historyKey, pathname: location.pathname, viewState });
  saveRef.current = { key: historyKey, pathname: location.pathname, viewState };

  const persistViewState = useCallback(() => {
    const { key, pathname: savedPath, viewState: state } = saveRef.current;
    // Only ever file a snapshot under this page's own history entry.
    if (!matchPath(PATTERNS.allRecords, savedPath)) return;
    saveSearchViewState(key, { ...state, scrollY: scrollYRef.current });
  }, []);

  // Save shortly after each change (debounced: facet search boxes change on
  // every keystroke), plus immediately on unmount and on pagehide (reload,
  // tab close) so the last change isn't lost. Waits for the session so the
  // pre-hydration defaults never overwrite a snapshot about to be restored.
  useEffect(() => {
    if (!hasLoaded) return;
    const timer = setTimeout(persistViewState, VIEW_STATE_SAVE_DELAY_MS);
    return () => clearTimeout(timer);
  }, [hasLoaded, viewState, historyKey, persistViewState]);

  useEffect(() => {
    if (!hasLoaded) return;
    window.addEventListener("pagehide", persistViewState);
    return () => window.removeEventListener("pagehide", persistViewState);
  }, [hasLoaded, persistViewState]);

  useEffect(() => {
    let frame = 0;
    const onScroll = () => {
      // While a restore is pending, the short initial page must not record 0.
      if (pendingScrollRestoreRef.current !== null) return;
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(() => {
        scrollYRef.current = window.scrollY;
      });
    };
    window.addEventListener("scroll", onScroll, { passive: true });
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener("scroll", onScroll);
      persistViewState();
    };
  }, [persistViewState]);

  // Restore the scroll position once the restored page of results is on
  // screen. Runs after the first fetch settles even with no rows, so scroll
  // tracking always resumes (an empty page just can't scroll).
  useEffect(() => {
    if (pendingScrollRestoreRef.current === null) return;
    if (!hasLoaded || loading || isInitialSearchPending || !hasFetchedRecords) return;
    const target = pendingScrollRestoreRef.current;
    const frame = requestAnimationFrame(() => {
      window.scrollTo({ top: target });
      scrollYRef.current = window.scrollY;
      pendingScrollRestoreRef.current = null;
    });
    return () => cancelAnimationFrame(frame);
  }, [hasLoaded, loading, isInitialSearchPending, hasFetchedRecords, tableData]);

  // Clamp currentPage if totalPages shrinks below it (edge case when filters
  // reduce the result set to fewer pages than the user was on).
  useEffect(() => {
    if (currentPage > totalPages) setCurrentPage(totalPages);
  }, [currentPage, totalPages]);

  // Do not render until the project session is ready — avoids a flash of
  // incomplete data or a double-fetch on mount.
  if (!hasLoaded) return null;

  /* ─── Render ────────────────────────────────────────────────────────────── */

  return (
    <main className="min-h-screen bg-base-200/30">
      {/* ── Page header: title, project dropdown, search bar ──────────────── */}
      <section className="border-b border-base-300/50 bg-base-100">
        <div className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-3 py-5 sm:px-6 lg:px-8">
          <div className="flex flex-col gap-4 lg:flex-row lg:items-end lg:justify-between">
            <div className="space-y-3">
              <div>
                <p className="text-xs font-semibold uppercase tracking-wide text-base-content/60">
                  {t.translations.DATA_CATALOG}
                </p>
                <h1 className="text-2xl font-bold text-base-content sm:text-3xl">
                  {t.translations.ALL_RECORDS}
                </h1>
              </div>
              <ProjectDropdown
                projects={projects}
                onSelectionChange={handleProjectSelectionChange}
                defaultSelected={dropdownDefaultSelected}
                disabled={isBulkMode}
              />
            </div>

            <SearchBar
              placeholder={t.translations.SEARCH}
              value={searchTerm}
              onChange={(e) => setSearchTerm(e.target.value)}
              onSubmit={handleSubmit}
              activeFilters={activeFilters}
              onRemoveFilter={handleRemoveFilter}
              onClearAll={clearAllFilters}
              resultCount={totalCount}
              showResultsMessage={activeFilters.length > 0}
              suggestions={suggestions}
              onSuggestionSelect={handleSuggestionSelect}
              isLoadingSuggestions={isLoadingSuggestions}
              recentSearches={recentSearches}
              onRecentSearchSelect={handleRecentSearchSelect}
              onRecentSearchRemove={removeRecentSearch}
              onRecentSearchesClear={clearRecentSearches}
              className="w-full lg:max-w-xl"
            />
          </div>
        </div>
      </section>

      {/* ── Main content ──────────────────────────────────────────────────── */}
      <section className="mx-auto flex w-full max-w-7xl flex-col gap-4 px-3 py-5 sm:px-6 lg:px-8">
        {/* Result count and action badges */}
        <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div className="text-sm text-base-content/70">
            {pageStart}-{pageEnd} {t.translations.OF} {totalCountLabel}
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              disabled={isApplyingBulkTags}
              className="cursor-pointer text-sm font-semibold underline underline-offset-2 hover:text-primary disabled:cursor-not-allowed disabled:opacity-50"
              onClick={() => {
                if (isBulkMode) {
                  handleCancelBulkTags();
                } else {
                  setIsBulkMode(true);
                }
              }}
            >
              {isBulkMode
                ? t.translations.CANCEL_SELECTION
                : t.translations.SELECTED_RECORDS}
            </button>
            {isBulkMode && (
              <button
                type="button"
                className="btn btn-sm btn-primary"
                onClick={handleApplyBulkTags}
                disabled={
                  selectedRecordCount === 0 ||
                  !hasPendingBulkTagChanges ||
                  isApplyingBulkTags
                }
              >
                {isApplyingBulkTags ? "Applying..." : "Apply Changes"}
              </button>
            )}
            {activeFilters.length > 0 && (
              <button
                type="button"
                onClick={clearAllFilters}
                className="btn btn-sm btn-ghost"
              >
                {t.translations.CLEAR_SEARCH}
              </button>
            )}
            {statusFilter === "archived" && totalCount > 0 && (
              <span className="badge badge-warning badge-outline">
                <ArchiveBoxIcon className="size-3" />
                {totalCount}
              </span>
            )}
          </div>
        </div>

        {/* Active search term pills — hidden when no terms are active */}
        <ActiveFiltersBar
          activeFilters={activeFilters}
          onRemoveFilter={handleRemoveFilter}
        />

        {/* Two-column layout: sidebar on left, record list on right */}
        <div className="grid grid-cols-1 gap-5 lg:grid-cols-[22rem_minmax(0,1fr)]">
          <div className="space-y-4 lg:sticky lg:top-4 lg:self-start">
            <FilterSidebar
              statusFilter={statusFilter}
              onStatusFilterChange={setStatusFilter}
              selectedClassFilters={selectedClassFilters}
              onToggleClassFilter={toggleClassFilter}
              filteredClassFacetOptions={filteredClassFacetOptions}
              classFacetQuery={classFacetQuery}
              onClassFacetQueryChange={setClassFacetQuery}
              selectedTagFilters={selectedTagFilters}
              onToggleTagFilter={toggleTagFilter}
              filteredTagFacetOptions={filteredTagFacetOptions}
              tagFacetQuery={tagFacetQuery}
              onTagFacetQueryChange={setTagFacetQuery}
              activeFacetCount={activeFacetCount}
              onClearFacetFilters={clearFacetFilters}
            />

            {isBulkMode && (
              <ManageTagsCard
                selectedRecordCount={selectedRecordCount}
                bulkTagQuery={bulkTagQuery}
                onBulkTagQueryChange={setBulkTagQuery}
                availableTags={visibleAvailableTags}
                getBulkTagState={getBulkTagState}
                onToggleBulkTag={toggleBulkTag}
                showProjectScopeNotice={effectiveProjectIds.length > 1}
              />
            )}
          </div>

          {/* Record list */}
          <div className="min-w-0">
            <div className="max-h-[705px] overflow-y-auto rounded-box border border-base-300/50 bg-base-100 shadow-sm">
              {loading === true ? (
                <div className="divide-y divide-base-200">
                  {times(6).map((i) => (
                    <article
                      key={i}
                      className={`grid grid-cols-1 gap-3 p-4 ${
                        isBulkMode
                          ? "md:grid-cols-[auto_minmax(0,1fr)_auto]"
                          : "md:grid-cols-[minmax(0,1fr)_auto]"
                      }`}
                    >
                      {isBulkMode && (
                        <div className="flex items-start pt-1">
                          <Skeleton width={20} height={20} />
                        </div>
                      )}

                      <div className="min-w-0">
                        <div className="mb-2 flex flex-wrap items-center gap-2">
                          <Skeleton width={54} height={24} />
                          <Skeleton width={128} height={24} />
                          {i % 4 === 0 && <Skeleton width={92} height={24} />}
                        </div>
                        <Skeleton height={20} width="48%" />
                        <div className="mt-1">
                          <Skeleton height={16} width="76%" />
                        </div>
                        <div className="mt-3 flex flex-wrap items-center gap-x-4 gap-y-2">
                          <Skeleton height={14} width={132} />
                          <Skeleton height={14} width={156} />
                          <Skeleton height={14} width={118} />
                        </div>
                      </div>

                      <div className="flex items-center justify-end">
                        <Skeleton width={40} height={32} />
                      </div>
                    </article>
                  ))}
                </div>
              ) : currentRecords.length === 0 ? (
                <div className="flex flex-col items-center py-16 text-center">
                  <DocumentTextIcon className="size-12 text-base-content/30" />
                  <h2 className="card-title">
                    {t.translations.NO_RECORDS_FOUND}
                  </h2>
                  <p className="max-w-md text-sm text-base-content/60">
                    {t.translations.NO_RECORDS}
                  </p>
                  {(activeFilters.length > 0 || activeFacetCount > 0) && (
                    <button
                      type="button"
                      className="btn btn-sm btn-primary mt-4"
                      onClick={clearAllSearchCriteria}
                    >
                      {t.translations.CLEAR_SEARCH}
                    </button>
                  )}
                </div>
              ) : (
                <div className="divide-y divide-base-200">
                  {currentRecords.map((record) => (
                    <RecordCard
                      key={`${record.projectId}-${record.id}`}
                      record={record}
                      activeSearchTerms={activeSearchTerms}
                      isBulkMode={isBulkMode}
                      isSelected={selectedRecordKeys.includes(
                        getRecordKey(record),
                      )}
                      onToggleSelected={toggleRecordSelection}
                    />
                  ))}
                </div>
              )}
            </div>

            <PaginationControls
              currentPage={currentPage}
              pageSize={pageSize}
              totalPages={totalPages}
              totalIsApproximate={totalCountIsApproximate}
              onPageChange={setCurrentPage}
              onPageSizeChange={setPageSize}
            />
          </div>
        </div>
      </section>
    </main>
  );
}
