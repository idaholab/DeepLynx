"use client";

import { QueryBuilderQuery } from "@/shared/types/types";
import { CustomQueryRequestDto } from "@/shared/types/requestDTOs";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import { useLocation } from "react-router-dom";
import { translations } from "@/shared/lib/translations";
import {
  MagnifyingGlassIcon,
  PlusIcon,
  XMarkIcon,
  FunnelIcon,
  CalendarIcon,
  TagIcon,
  CircleStackIcon,
  Squares2X2Icon,
  TrashIcon,
  ChevronDownIcon,
  BoltIcon,
  BookmarkIcon,
} from "@heroicons/react/24/outline";
import SaveSearchModal from "@/features/data-catalog/components/SaveSearchModal";
import { useCallback, useEffect, useMemo, useState, useRef } from "react";
import { DatePicker } from "@/features/data-catalog/components/DatePicker";
import ProjectDropdown from "@/shared/components/ProjectDropdown";
import {
  ClassResponseDto,
  DataSourceResponseDto,
  QueryRecordViewResponseDto,
  TagResponseDto,
} from "@/shared/types/responseDTOs";
import { getAllClassesOrg } from "@/shared/api/classServices";
import { getAllDataSourcesOrg } from "@/shared/api/dataSourceServices";
import { getAllTagsOrg } from "@/shared/api/tagServices";
import { queryBuilder } from "@/shared/api/queryServices";
import {
  getSavedSearchById,
  saveSearch,
} from "@/shared/api/savedSearchServices";
import RecordSearchList from "@/features/data-catalog/components/RecordSearchList";
import { useLanguage } from "@/core/providers/Language";
import SavedSearchesWidget from "@/shared/components/SavedSearchesWidget";

// ============================================================================
// Types & Constants
// ============================================================================

type Props = {
  initialProjects: { id: string; name: string }[];
  initialSelectedProjects: string[];
  initialSearchTerm: string;
  connectors?: string[];
  filters?: { name: string; value: string }[];
  operators?: string[];
  values?: string[];
  organizationId: number;
  /** When provided the component immediately executes this saved search on mount */
  savedSearchId?: number;
};

const FILTER_TYPES = [
  { icon: Squares2X2Icon, label: "Class", value: "class_name", color: "primary" },
  { icon: TagIcon, label: "Tags", value: "tags", color: "success" },
  { icon: CircleStackIcon, label: "Data Source", value: "data_source_name", color: "secondary" },
  { icon: CalendarIcon, label: "Time Range", value: "last_updated_at", color: "warning" },
] as const;

const newId = () => Math.random().toString(36).slice(2, 10);
const emptyRow = (): QueryBuilderQuery => ({
  id: newId(),
  query: {
    connector: "",
    filter: "",
    operator: "",
    value: "",
    jsonKey: "",
    jsonValue: "",
  },
});

const QUERY_RESULTS_PAGE_SIZE = 10;

type QueryResultsCriteria = {
  queryDtos: CustomQueryRequestDto[];
  projectIds: number[];
  textSearch?: string | null;
};

const initialResultsPagination = () => ({
  pageNumber: 1,
  pageSize: QUERY_RESULTS_PAGE_SIZE,
  totalCount: 0,
  totalPages: 1,
});
// ============================================================================
// Sub-Components
// ============================================================================

interface SearchBarProps {
  searchTerm: string;
  onSearchChange: (value: string) => void;
  onSearch: () => void;
  showFilters: boolean;
  onToggleFilters: () => void;
  activeFilterCount: number;
  onClearAll: () => void;
  canSearch: boolean;
  isLoadingSavedSearch: boolean;
  onSaveSearch: () => void;
}

function SearchBar({
  searchTerm,
  onSearchChange,
  onSearch,
  showFilters,
  onToggleFilters,
  activeFilterCount,
  onClearAll,
  canSearch,
  isLoadingSavedSearch,
  onSaveSearch,
}: SearchBarProps) {
  const { t } = useLanguage();

  return (
    <div className="bg-base-200 rounded-t-lg p-4 border border-b-0 border-base-content/10">
      <div className="relative">
        <MagnifyingGlassIcon className="absolute text-base-content/40 left-4 top-1/2 -translate-y-1/2 w-5 h-5" />
        <input
          type="text"
          value={searchTerm}
          onChange={(e) => onSearchChange(e.target.value)}
          onKeyDown={(e) => e.key === "Enter" && onSearch()}
          placeholder="Search across all records..."
          className="input input-bordered w-full pl-12 pr-4 bg-base-100 text-base-content placeholder:text-base-content/40 focus:outline-primary"
        />
      </div>

      <div className="flex items-center justify-between mt-4">
        <div className="flex items-center gap-3">
          <button
            onClick={onToggleFilters}
            className={`btn btn-sm gap-2 ${showFilters
              ? "btn-primary"
              : "btn-ghost border border-base-content/20 hover:border-base-content/40"
              }`}
          >
            <FunnelIcon className="w-4 h-4" />
            {t.translations.ADDITIONAL_FILTERS}
            {activeFilterCount > 0 && (
              <span className="badge badge-neutral badge-sm">{activeFilterCount}</span>
            )}
          </button>

          {activeFilterCount > 0 && (
            <button
              onClick={onClearAll}
              className="text-xs gap-1 flex hover:underline"
            >
              <XMarkIcon className="w-4 h-4" />
              Clear all filters
            </button>
          )}
        </div>

        <div className="flex items-center gap-2">
          <button
            onClick={onSaveSearch}
            disabled={!canSearch || isLoadingSavedSearch}
            className="btn btn-sm btn-ghost border border-base-content/20 hover:border-base-content/40 gap-2"
          >
            <BookmarkIcon className="w-4 h-4" />
            Save Search
          </button>

          <button
            onClick={onSearch}
            disabled={!canSearch || isLoadingSavedSearch}
            className="btn btn-primary btn-sm gap-2"
          >
            {isLoadingSavedSearch ? (
              <span className="loading loading-spinner loading-xs" />
            ) : (
              <BoltIcon className="w-4 h-4" />
            )}
            {t.translations.SEARCH_RECORDS}
          </button>
        </div>
      </div>
    </div>
  );
}

// ---- FilterRow --------------------------------------------------------------

interface FilterRowProps {
  row: QueryBuilderQuery;
  index: number;
  showConnector: boolean;
  connectors: string[];
  filters: { name: string; value: string }[];
  operators: string[];
  classes: ClassResponseDto[];
  datasources: DataSourceResponseDto[];
  tags: TagResponseDto[];
  projects: { id: string; name: string }[];
  isLoadingClasses: boolean;
  isLoadingDataSources: boolean;
  isLoadingTags: boolean;
  onUpdate: (id: string, patch: Partial<QueryBuilderQuery>) => void;
  onRemove: (id: string) => void;
  onFieldChange: (field: string) => void;
  onSearch: () => void;
}

function FilterRow({
  row,
  index,
  showConnector,
  connectors,
  filters,
  operators,
  classes,
  datasources,
  tags,
  projects,
  isLoadingClasses,
  isLoadingDataSources,
  isLoadingTags,
  onUpdate,
  onRemove,
  onFieldChange,
  onSearch,
}: FilterRowProps) {
  const getFilterIcon = (field: string) => {
    const type = FILTER_TYPES.find((t) => t.value === field);
    return type ? type.icon : FunnelIcon;
  };

  const getFilterColor = (field: string) => {
    const type = FILTER_TYPES.find((t) => t.value === field);
    return type ? type.color : "base-content";
  };

  const getFilteredOperators = () => {
    if (row.query.filter === "properties") return ["KEY_VALUE"];
    if (row.query.filter === "last_updated_at") return ["<", ">", "="];
    if (
      ["class_name", "original_id", "data_source_name", "tags"].includes(
        row.query.filter
      )
    ) {
      return operators.filter(
        (op) => op !== "<" && op !== ">" && op !== "KEY_VALUE"
      );
    }
    return operators;
  };

  const Icon = getFilterIcon(row.query.filter);
  const color = getFilterColor(row.query.filter);
  const { t } = useLanguage();

  const handleEnterSearch = (
    e: React.KeyboardEvent<HTMLInputElement | HTMLSelectElement>
  ) => {
    if (e.key === "Enter" && !e.nativeEvent.isComposing) {
      e.preventDefault();
      onSearch();
    }
  };

  return (
    <div className="card bg-base-100 border border-base-content/10 hover:border-primary/40 transition-colors shadow-sm">
      <div className="card-body p-4">
        <div className="flex items-start gap-3">
          {showConnector && (
            <div className="pt-1">
              <select
                className="select select-sm select-bordered bg-base-100 text-base-content font-semibold"
                value={row.query.connector ?? ""}
                onChange={(e) =>
                  onUpdate(row.id, {
                    query: { ...row.query, connector: e.target.value },
                  })
                }
              >
                <option value="" disabled>
                  {t.translations.CONNECTOR}
                </option>
                {connectors.map((opt) => (
                  <option key={opt} value={opt}>
                    {opt}
                  </option>
                ))}
              </select>
            </div>
          )}

          <div className="flex-1 grid grid-cols-12 gap-3">
            <div className="col-span-4">
              <div className="relative">
                {row.query.filter && (
                  <div className="absolute left-3 top-1/2 -translate-y-1/2 p-1 rounded opacity-70">
                    <Icon className={`w-3 h-3 text-${color}`} />
                  </div>
                )}
                <select
                  className="select select-sm select-bordered w-full pl-10 appearance-none bg-base-100 text-base-content"
                  value={row.query.filter}
                  onChange={(e) => {
                    onUpdate(row.id, {
                      query: { ...row.query, filter: e.target.value },
                    });
                    onFieldChange(e.target.value);
                  }}
                  onKeyDown={handleEnterSearch}
                >
                  <option value="" disabled>
                    {t.translations.FILTER}
                  </option>
                  {filters.map((opt) => (
                    <option key={opt.name} value={opt.value}>
                      {opt.name}
                    </option>
                  ))}
                </select>
              </div>
            </div>

            <div className="col-span-3">
              <select
                className="select select-sm select-bordered w-full bg-base-100 text-base-content"
                value={row.query.operator}
                onChange={(e) =>
                  onUpdate(row.id, {
                    query: { ...row.query, operator: e.target.value },
                  })
                }
                onKeyDown={handleEnterSearch}
              >
                <option value="" disabled>
                  {t.translations.OPERATOR}
                </option>
                {getFilteredOperators().map((opt) => (
                  <option key={opt} value={opt}>
                    {opt}
                  </option>
                ))}
              </select>
            </div>

            <ValueInput
              row={row}
              classes={classes}
              datasources={datasources}
              tags={tags}
              projects={projects}
              isLoadingClasses={isLoadingClasses}
              isLoadingDataSources={isLoadingDataSources}
              isLoadingTags={isLoadingTags}
              onUpdate={onUpdate}
              onSearch={onSearch}
            />
          </div>

          {index > 0 && (
            <button
              onClick={() => onRemove(row.id)}
              className="btn btn-ghost btn-sm text-error hover:bg-error/10"
            >
              <TrashIcon className="w-4 h-4" />
            </button>
          )}
        </div>
      </div>
    </div>
  );
}

// ---- ProjectGroupedSelect ---------------------------------------------------
// Native selects cannot reliably show a project boundary, so this keeps the
// project context visible when two projects contain identically named values.
type GroupedOption = { id: number; name: string; projectId: number };

function ProjectGroupedSelect({
  value,
  options,
  projects,
  placeholder,
  disabled,
  isLoading,
  emptyMessage,
  onChange,
}: {
  value: string;
  options: GroupedOption[];
  projects: { id: string; name: string }[];
  placeholder: string;
  disabled?: boolean;
  isLoading?: boolean;
  emptyMessage: string;
  onChange: (value: string) => void;
}) {
  const [open, setOpen] = useState(false);
  const selectRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const close = (event: MouseEvent) => {
      if (selectRef.current && !selectRef.current.contains(event.target as Node)) {
        setOpen(false);
      }
    };
    document.addEventListener("mousedown", close);
    return () => document.removeEventListener("mousedown", close);
  }, []);

  const groups = useMemo(() => {
    const projectNames = new Map(projects.map((project) => [Number(project.id), project.name]));
    const byProject = new Map<number, GroupedOption[]>();
    options.forEach((option) => {
      const group = byProject.get(option.projectId) ?? [];
      group.push(option);
      byProject.set(option.projectId, group);
    });

    return Array.from(byProject.entries()).map(([projectId, projectOptions]) => ({
      project: {
        id: String(projectId),
        name: projectNames.get(projectId) ?? `Project ${projectId}`,
      },
      options: projectOptions,
    }));
  }, [options, projects]);

  const selected = options.find((option) => option.name === value);

  return (
    <div className="relative col-span-5" ref={selectRef}>
      <button
        type="button"
        aria-haspopup="listbox"
        aria-expanded={open}
        disabled={disabled}
        onClick={() => setOpen((isOpen) => !isOpen)}
        className="select select-sm select-bordered w-full bg-base-100 text-left font-normal disabled:opacity-60"
      >
        <span className={selected ? "text-base-content" : "text-base-content/40"}>
          {isLoading ? "Loading..." : selected?.name ?? placeholder}
        </span>
      </button>

      {open && !disabled && (
        <div
          role="listbox"
          className="absolute left-0 right-0 top-full z-30 mt-1 max-h-72 overflow-y-auto rounded-box border border-base-content/15 bg-base-100 p-1 shadow-xl"
        >
          {groups.length === 0 ? (
            <div className="px-3 py-2 text-sm text-base-content/50">
              {isLoading ? "Loading..." : emptyMessage}
            </div>
          ) : (
            groups.map(({ project, options: projectOptions }) => (
              <div key={project.id}>
                <div className="border-b border-base-content/15 px-3 pb-1 pt-2 text-[10px] font-bold uppercase tracking-[0.12em] text-base-content/50">
                  {project.name}
                </div>
                {projectOptions.map((option) => (
                  <button
                    key={`${project.id}-${option.id}`}
                    type="button"
                    role="option"
                    aria-selected={option.name === value}
                    onClick={() => {
                      onChange(option.name);
                      setOpen(false);
                    }}
                    className="block w-full truncate px-3 py-2 text-left text-sm hover:bg-base-200 aria-selected:bg-primary/10 aria-selected:font-semibold"
                  >
                    {option.name}
                  </button>
                ))}
              </div>
            ))
          )}
        </div>
      )}
    </div>
  );
}

// ---- ValueInput -------------------------------------------------------------

interface ValueInputProps {
  row: QueryBuilderQuery;
  classes: ClassResponseDto[];
  datasources: DataSourceResponseDto[];
  tags: TagResponseDto[];
  projects: { id: string; name: string }[];
  isLoadingClasses: boolean;
  isLoadingDataSources: boolean;
  isLoadingTags: boolean;
  onUpdate: (id: string, patch: Partial<QueryBuilderQuery>) => void;
  onSearch: () => void;
}

function ValueInput({
  row,
  classes,
  datasources,
  tags,
  projects,
  isLoadingClasses,
  isLoadingDataSources,
  isLoadingTags,
  onUpdate,
  onSearch,
}: ValueInputProps) {
  const baseInputClass =
    "input input-sm input-bordered bg-base-100 text-base-content placeholder:text-base-content/40";
  const { t } = useLanguage();

  const handleEnterSearch = (
    e: React.KeyboardEvent<HTMLInputElement | HTMLSelectElement>
  ) => {
    if (e.key === "Enter" && !e.nativeEvent.isComposing) {
      e.preventDefault();
      onSearch();
    }
  };

  if (row.query.filter === "last_updated_at") {
    return (
      <div className="col-span-5">
        <DatePicker
          row={row}
          onChange={(dateTime: string) =>
            onUpdate(row.id, { query: { ...row.query, value: dateTime } })
          }
          onKeyDown={handleEnterSearch}
        />
      </div>
    );
  }

  if (row.query.filter === "properties") {
    return (
      <div className="col-span-5 grid grid-cols-2 gap-2">
        <input
          type="text"
          placeholder="Key"
          value={row.query.jsonKey ?? ""}
          onChange={(e) =>
            onUpdate(row.id, { query: { ...row.query, jsonKey: e.target.value } })
          }
          onKeyDown={handleEnterSearch}
          className={`${baseInputClass} w-full`}
        />
        <input
          type="text"
          placeholder="Value"
          value={row.query.jsonValue ?? ""}
          onChange={(e) =>
            onUpdate(row.id, {
              query: { ...row.query, jsonValue: e.target.value },
            })
          }
          onKeyDown={handleEnterSearch}
          className={`${baseInputClass} w-full`}
        />
      </div>
    );
  }

  if (row.query.filter === "original_id") {
    return (
      <div className="col-span-5">
        <input
          type="text"
          placeholder={t.translations.VALUE}
          value={row.query.value ?? ""}
          onChange={(e) =>
            onUpdate(row.id, { query: { ...row.query, value: e.target.value } })
          }
          onKeyDown={handleEnterSearch}
          className={`${baseInputClass} w-full`}
        />
      </div>
    );
  }

  if (["class_name", "data_source_name", "tags"].includes(row.query.filter)) {
    if (row.query.operator === "LIKE") {
      return (
        <div className="col-span-5">
          <input
            type="text"
            placeholder={t.translations.VALUE}
            value={row.query.value ?? ""}
            onChange={(e) =>
              onUpdate(row.id, {
                query: { ...row.query, value: e.target.value },
              })
            }
            onKeyDown={handleEnterSearch}
            className={`${baseInputClass} w-full`}
          />
        </div>
      );
    } else {
      return (
        <div className="col-span-5">
          <ProjectGroupedSelect
            value={row.query.value ?? ""}
            projects={projects}
            options={
              row.query.filter === "class_name"
                ? classes.map((opt) => ({
                    id: opt.id,
                    name: opt.name,
                    projectId: Number((opt as ClassResponseDto & { projectId?: number }).projectid ?? (opt as ClassResponseDto & { projectId?: number }).projectId),
                  }))
                : row.query.filter === "data_source_name"
                  ? datasources.map((opt) => ({
                      id: opt.id,
                      name: opt.name,
                      projectId: Number((opt as DataSourceResponseDto & { projectId?: number }).projectid ?? (opt as DataSourceResponseDto & { projectId?: number }).projectId),
                    }))
                  : tags.map((opt) => ({ id: opt.id, name: opt.name, projectId: Number(opt.projectId) }))
            }
            placeholder={t.translations.VALUE}
            isLoading={
              (row.query.filter === "class_name" && isLoadingClasses) ||
              (row.query.filter === "data_source_name" && isLoadingDataSources) ||
              (row.query.filter === "tags" && isLoadingTags)
            }
            disabled={
              (row.query.filter === "class_name" && isLoadingClasses) ||
              (row.query.filter === "data_source_name" && isLoadingDataSources) ||
              (row.query.filter === "tags" && isLoadingTags)
            }
            emptyMessage={
              row.query.filter === "class_name"
                ? "No classes found"
                : row.query.filter === "data_source_name"
                  ? "No datasources found"
                  : "No tags found"
            }
            onChange={(value) =>
              onUpdate(row.id, { query: { ...row.query, value } })
            }
          />
        </div>
      );
    }
  }

  return (
    <div className="col-span-5">
      <input
        type="text"
        placeholder={t.translations.VALUE}
        value={row.query.value ?? ""}
        onChange={(e) =>
          onUpdate(row.id, { query: { ...row.query, value: e.target.value } })
        }
        onKeyDown={handleEnterSearch}
        className={`${baseInputClass} w-full`}
      />
    </div>
  );
}

// ---- EmptyResultsState ------------------------------------------------------

function EmptyResultsState() {
  const { t } = useLanguage();

  return (
    <div className="card bg-base-200 border border-base-content/10">
      <div className="card-body">
        <div className="text-center py-16">
          <div className="w-16 h-16 bg-base-300 rounded-full flex items-center justify-center mx-auto mb-4">
            <CircleStackIcon className="w-8 h-8 text-base-content/40" />
          </div>
          <h4 className="text-lg font-semibold text-base-content mb-2">
            {t.translations.NO_RECORDS}
          </h4>
          <p className="text-sm text-base-content/50 max-w-md mx-auto">
            Try adjusting your search terms or filters
          </p>
        </div>
      </div>
    </div>
  );
}

// ============================================================================
// Custom Hooks
// ============================================================================

function useFilterData(
  organizationId: number,
  selectedProjects: string[],
  hasLoaded: boolean,
  currentProjectId: string
) {
  const [classes, setClasses] = useState<ClassResponseDto[]>([]);
  const [datasources, setDataSources] = useState<DataSourceResponseDto[]>([]);
  const [tags, setTags] = useState<TagResponseDto[]>([]);
  const [isLoadingClasses, setIsLoadingClasses] = useState(false);
  const [isLoadingDataSources, setIsLoadingDataSources] = useState(false);
  const [isLoadingTags, setIsLoadingTags] = useState(false);

  useEffect(() => {
    if (!hasLoaded || !currentProjectId) return;

    const projects = selectedProjects.map(Number);

    const loadClasses = async () => {
      try {
        setIsLoadingClasses(true);
        const { items: data } = await getAllClassesOrg(organizationId, projects);
        setClasses(data);
      } catch (error) {
        console.error("Failed to fetch classes:", error);
        setClasses([]);
      } finally {
        setIsLoadingClasses(false);
      }
    };

    const loadDataSources = async () => {
      try {
        setIsLoadingDataSources(true);
        const data = await getAllDataSourcesOrg(organizationId, projects);
        setDataSources(data);
      } catch (error) {
        console.error("Failed to fetch datasources:", error);
        setDataSources([]);
      } finally {
        setIsLoadingDataSources(false);
      }
    };

    const loadTags = async () => {
      try {
        setIsLoadingTags(true);
        const data = await getAllTagsOrg(organizationId, projects);
        setTags(data.items);
      } catch (error) {
        console.error("Failed to fetch tags:", error);
        setTags([]);
      } finally {
        setIsLoadingTags(false);
      }
    };

    loadClasses();
    loadDataSources();
    loadTags();
  }, [hasLoaded, currentProjectId, selectedProjects, organizationId]);

  return {
    classes,
    datasources,
    tags,
    isLoadingClasses,
    isLoadingDataSources,
    isLoadingTags,
    setClasses,
    setDataSources,
    setTags,
  };
}

// ============================================================================
// Main Component
// ============================================================================

export default function QueryBuilderClient({
  initialProjects,
  initialSelectedProjects,
  initialSearchTerm,
  connectors = ["AND", "OR"],
  filters = [
    { name: "Class", value: "class_name" },
    { name: "Tag", value: "tags" },
    { name: "Original Data ID", value: "original_id" },
    { name: "Time Range", value: "last_updated_at" },
    { name: "Data Source", value: "data_source_name" },
    { name: "Properties", value: "properties" },
  ],
  operators = ["=", "<", ">", "LIKE", "KEY_VALUE"],
  values = [],
  organizationId,
  savedSearchId,
}: Props) {
  const { t } = useLanguage();

  // ---- State ----------------------------------------------------------------
  const [projects] = useState(initialProjects);
  const [selectedProjects, setSelectedProjects] = useState<string[]>(initialSelectedProjects);
  const [records, setQueriedRecords] = useState<QueryRecordViewResponseDto[] | null>(null);
  const [resultsPagination, setResultsPagination] = useState(initialResultsPagination);
  const [pageSize, setPageSize] = useState(QUERY_RESULTS_PAGE_SIZE);
  const [submittedCriteria, setSubmittedCriteria] = useState<QueryResultsCriteria | null>(null);
  const [isSearchingRecords, setIsSearchingRecords] = useState(false);
  const [searchTerm, setSearchTerm] = useState(initialSearchTerm ?? "");
  const [showFilters, setShowFilters] = useState(true);
  const [rows, setRows] = useState<QueryBuilderQuery[]>([emptyRow()]);
  const [isLoadingSavedSearch, setIsLoadingSavedSearch] = useState(false);
  const [savedSearchesOpen, setSavedSearchesOpen] = useState(false);

  // Save-search modal state
  const [saveModalOpen, setSaveModalOpen] = useState(false);
  const [saveAlias, setSaveAlias] = useState("");
  const [isSaving, setIsSaving] = useState(false);
  const [savedSearchesKey, setSavedSearchesKey] = useState(0);

  const { project, hasLoaded } = useProjectSession();
  // Changes on every navigation, even to an identical URL. Running a saved
  // search pushes ?savedSearchId=N; after "Clear" the URL still carries the
  // same N, so without this the load effect below would never run again.
  const { key: locationKey } = useLocation();

  // ---- Computed values ------------------------------------------------------
  const currentProjectId = useMemo<string>(() => {
    const firstProjectId = projects.length > 0 ? String(projects[0].id) : "";
    if (
      selectedProjects.length === 0 ||
      selectedProjects.includes("ALL") ||
      selectedProjects.length === projects.length
    ) {
      return firstProjectId;
    }
    return String(selectedProjects[0]);
  }, [projects, selectedProjects]);

  const selectedProjectIds = useMemo(
    () =>
      selectedProjects.length === 0 ||
        selectedProjects.includes("ALL") ||
        selectedProjects.length === projects.length
        ? projects.map((p) => Number(p.id))
        : selectedProjects.map(Number).filter(Number.isFinite),
    [projects, selectedProjects]
  );
  const activeFilterCount = useMemo(
    () => rows.filter((r) => r.query.filter !== "").length,
    [rows]
  );

  // ---- Filter data hook -----------------------------------------------------
  const {
    classes,
    datasources,
    tags,
    isLoadingClasses,
    isLoadingDataSources,
    isLoadingTags,
    setClasses,
    setDataSources,
    setTags,
  } = useFilterData(organizationId, selectedProjects, hasLoaded, currentProjectId);

  // ---- Execute saved search on mount ----------------------------------------
  useEffect(() => {
    if (!savedSearchId || !hasLoaded) return;

    const run = async () => {
      try {
        setIsLoadingSavedSearch(true);

        // Use initialSelectedProjects directly — it's the stable prop value
        // from the URL params, not the potentially-not-yet-updated state
        const projectIds =
          initialSelectedProjects.length === 0 || initialSelectedProjects.includes("ALL")
            ? projects.map((p) => Number(p.id))
            : initialSelectedProjects.map(Number);

        const savedSearch = await getSavedSearchById(savedSearchId);
        const savedSearchText = savedSearch.query?.textSearch ?? "";
        const savedSearchFilters: CustomQueryRequestDto[] =
          savedSearch.query?.filter?.map((condition) => ({
            connector: condition.connector ?? "",
            filter: condition.filter ?? "",
            operator: condition.operator ?? "",
            value: condition.value ?? "",
            json: condition.json,
          })) ?? [];

        setSearchTerm(savedSearchText);

        if (savedSearch.query?.filter && savedSearch.query.filter.length > 0) {
          const populatedRows: QueryBuilderQuery[] = savedSearch.query.filter.map(
            (condition) => {
              let jsonKey = "";
              let jsonValue = "";
              if (condition.filter === "properties" && condition.json) {
                const separatorIndex = condition.json.indexOf("::");
                if (separatorIndex !== -1) {
                  jsonKey = condition.json.slice(0, separatorIndex);
                  jsonValue = condition.json.slice(separatorIndex + 2);
                } else {
                  jsonKey = condition.json;
                }
              }
              return {
                id: newId(),
                query: {
                  connector: condition.connector ?? "",
                  filter: condition.filter ?? "",
                  operator: condition.operator ?? "",
                  value: condition.value ?? "",
                  jsonKey,
                  jsonValue,
                },
              };
            }
          );
          setRows(populatedRows);
          setShowFilters(true);
        }

        await fetchResultsPage(1, {
          queryDtos: savedSearchFilters,
          projectIds,
          textSearch: savedSearchText,
        });
      } catch (error) {
        console.error("Failed to execute saved search:", error);
      } finally {
        setIsLoadingSavedSearch(false);
      }
    };

    run();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [savedSearchId, hasLoaded, locationKey]);

  // ---- Row management -------------------------------------------------------
  const addRow = () => setRows((r) => [...r, emptyRow()]);
  const removeRow = (id: string) =>
    setRows((r) => (r.length > 1 ? r.filter((x) => x.id !== id) : r));
  const updateRow = (id: string, patch: Partial<QueryBuilderQuery>) =>
    setRows((r) => r.map((row) => (row.id === id ? { ...row, ...patch } : row)));

  const reset = () => {
    setRows([emptyRow()]);
    setQueriedRecords(null);
    setResultsPagination(initialResultsPagination());
    setSubmittedCriteria(null);
    setSearchTerm("");
  };
  const hasValidQueries = (): boolean =>
    rows.map((r) => r.query).some(
      (q) =>
        q.filter !== "" ||
        q.operator !== "" ||
        q.value !== "" ||
        q.jsonKey !== "" ||
        q.jsonValue !== ""
    );

  const fetchResultsPage = useCallback(
    async (pageNumber: number, criteriaOverride?: QueryResultsCriteria) => {
      const criteria = criteriaOverride ?? submittedCriteria;
      if (!criteria) return;

      setIsSearchingRecords(true);
      try {
        const result = await queryBuilder(
          organizationId,
          criteria.queryDtos,
          criteria.projectIds,
          criteria.textSearch,
          pageNumber,
          pageSize
        );

        setQueriedRecords(result.items);
        setResultsPagination({
          pageNumber: result.pageNumber,
          pageSize: result.pageSize,
          totalCount: result.totalCount,
          totalPages: Math.max(1, result.totalPages),
        });
        setSubmittedCriteria(criteria);
      } catch (error) {
        console.error("Failed to fetch query results", error);
      } finally {
        setIsSearchingRecords(false);
      }
    },
    [organizationId, submittedCriteria, pageSize]
  );

  /** Re-runs the last submitted search at page 1 whenever the page size changes. */
  useEffect(() => {
    if (!submittedCriteria) return;
    fetchResultsPage(1);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [pageSize]);
  // ---- Handlers -------------------------------------------------------------
  const handleSubmit = async () => {
    const queryDtos = hasValidQueries() ? rows.map((r) => r.query) : [];

    await fetchResultsPage(1, {
      queryDtos,
      projectIds: selectedProjectIds,
      textSearch: searchTerm,
    });
  };
  const handleFieldChange = async (field: string) => {
    const projectIds = selectedProjects.map(Number);
    if (field === "class_name") {
      try {
        const { items } = await getAllClassesOrg(organizationId, projectIds);
        setClasses(items);
      } catch (err) {
        console.error("Failed to fetch classes:", err);
      }
    } else if (field === "data_source_name") {
      try {
        setDataSources(await getAllDataSourcesOrg(organizationId, projectIds));
      } catch (err) {
        console.error("Failed to fetch datasources:", err);
      }
    } else if (field === "tags") {
      try {
        const tagsResponse = await getAllTagsOrg(organizationId, projectIds);
        setTags(tagsResponse.items);
      } catch (err) {
        console.error("Failed to fetch tags:", err);
      }
    }
  };

  const handleSaveSearch = async () => {
    if (!saveAlias.trim()) return;
    try {
      setIsSaving(true);
      const queryDtos = rows
        .filter((r) => r.query.filter !== "")
        .map((r) => r.query);
      await saveSearch(queryDtos, searchTerm || undefined, saveAlias.trim());
      setSaveModalOpen(false);
      setSaveAlias("");
      setSavedSearchesKey((k) => k + 1); // 👈 add this
    } catch (error) {
      console.error("Failed to save search:", error);
    } finally {
      setIsSaving(false);
    }
  };

  // ---- Render ---------------------------------------------------------------
  return (
    <main className="min-h-screen bg-base-200/30 text-base-content">
      {/* Header */}
      <section className="border-b border-base-300 bg-base-100">
        <div className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-3 py-5 sm:px-6 lg:px-8">
          <div className="space-y-3">
            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-base-content/60">
                {t.translations.DATA_CATALOG}
              </p>
              <h1 className="text-2xl font-bold text-base-content sm:text-3xl">
                {t.translations.SEARCH_RECORDS}
              </h1>
            </div>
            <ProjectDropdown
              projects={projects}
              onSelectionChange={setSelectedProjects}
              defaultSelected={
                initialSelectedProjects.length ? initialSelectedProjects : undefined
              }
            />
          </div>
        </div>
      </section>

      {/* Main Content */}
      <section className="mx-auto w-full max-w-7xl px-3 py-5 sm:px-6 lg:px-8">
        <div>

          {/* Saved Searches Collapsible Bar */}
          <div className="mb-2">
            <button
              onClick={() => setSavedSearchesOpen((o) => !o)}
              className="w-full flex items-center justify-between px-6 p-3 text-sm font-medium rounded-lg bg-base-200 border border-base-content/10 text-base-content/70 hover:text-base-content hover:border-base-content/20 transition-all group"
            >
              <div className="flex items-center gap-2">
                <BookmarkIcon className="w-4 h-4" />
                <span className="font-semibold tracking-wide text-xs uppercase">
                  {t.translations.SAVED_SEARCHES}
                </span>
              </div>
              <div className="flex items-center gap-2 text-base-content/40 text-xs">
                <span>{savedSearchesOpen ? t.translations.HIDE : t.translations.SHOW}</span>
                <ChevronDownIcon
                  className={`w-4 h-4 transition-transform duration-200 ${savedSearchesOpen ? "rotate-180" : ""
                    }`}
                />
              </div>
            </button>

            <div
              className={`transition-all duration-300 ease-in-out overflow-hidden ${savedSearchesOpen ? "max-h-[800px] opacity-100" : "max-h-0 opacity-0"
                }`}
            >
              <div className="px-6 py-4 border border-t-0 border-base-content/10 rounded-b-lg bg-base-100 h-full">
                <SavedSearchesWidget
                  key={savedSearchesKey}
                  scope="catalog"
                  projects={[]}
                  catalogProjectIds={
                    selectedProjects.length === 0 ||
                    selectedProjects.includes("ALL") ||
                    selectedProjects.length === projects.length
                      ? []
                      : selectedProjects
                  }
                />
              </div>
            </div>
          </div>

          {/* Saved-search loading banner */}
          {isLoadingSavedSearch && (
            <div className="flex items-center justify-center gap-3 py-3 rounded-lg bg-primary/10 text-primary text-sm font-medium mb-4">
              <span className="loading loading-spinner loading-xs" />
              Running saved search…
            </div>
          )}

          {/* Search + Filters */}
          <div className="mb-6">
            <SearchBar
              searchTerm={searchTerm}
              onSearchChange={setSearchTerm}
              onSearch={handleSubmit}
              showFilters={showFilters}
              onToggleFilters={() => setShowFilters(!showFilters)}
              activeFilterCount={activeFilterCount}
              onClearAll={reset}
              canSearch={!!searchTerm || hasValidQueries()}
              isLoadingSavedSearch={isLoadingSavedSearch}
              onSaveSearch={() => setSaveModalOpen(true)}
            />

            {showFilters && (
              <div className="rounded-b-lg border border-t-0 border-base-content/10 bg-base-200 p-6 mt-0">
                <div className="mb-4">
                  <h3 className="text-sm font-bold uppercase tracking-wider text-base-content mb-1">
                    {t.translations.SELECT_FILTERS}
                  </h3>
                  {t.translations.BUILD_COMPLEX_QUERIES_BY_COMBINING_MULTIPLE_CONDITIONS}
                </div>

                <div className="space-y-3">
                  {rows.map((row, idx) => (
                    <FilterRow
                      key={row.id}
                      row={row}
                      index={idx}
                      showConnector={idx > 0}
                      connectors={connectors}
                      filters={filters}
                      projects={projects}
                      operators={operators}
                      classes={classes}
                      datasources={datasources}
                      tags={tags}
                      isLoadingClasses={isLoadingClasses}
                      isLoadingDataSources={isLoadingDataSources}
                      isLoadingTags={isLoadingTags}
                      onUpdate={updateRow}
                      onRemove={removeRow}
                      onFieldChange={handleFieldChange}
                      onSearch={handleSubmit}
                    />
                  ))}
                </div>

                <div className="flex items-center gap-3 mt-4 pt-3 border-t border-base-content/10">
                  <button
                    onClick={addRow}
                    className="btn btn-sm btn-ghost border border-base-content/20 hover:border-base-content/40 gap-2"
                  >
                    <PlusIcon className="w-4 h-4" />
                    {t.translations.FILTER}
                  </button>
                </div>
              </div>
            )}
          </div>

          {/* Results */}
          {isSearchingRecords && !records ? (
            <div className="flex items-center justify-center gap-3 rounded-lg bg-base-100 py-6 text-sm text-base-content/70">
              <span className="loading loading-spinner loading-xs" />
              Loading records...
            </div>
          ) : records && records.length > 0 ? (
            <RecordSearchList
              data={records}
              currentPage={resultsPagination.pageNumber}
              pageSize={resultsPagination.pageSize}
              totalCount={resultsPagination.totalCount}
              totalPages={resultsPagination.totalPages}
              isLoading={isSearchingRecords}
              onPageChange={fetchResultsPage}
              onPageSizeChange={setPageSize}
            />
          ) : (
            records && <EmptyResultsState />
          )}
        </div>
      </section>

      {/* Save Search Modal */}
      <SaveSearchModal
        isOpen={saveModalOpen}
        isSaving={isSaving}
        alias={saveAlias}
        onAliasChange={setSaveAlias}
        onSave={handleSaveSearch}
        onClose={() => {
          setSaveModalOpen(false);
          setSaveAlias("");
        }}
      />
    </main>
  );
}
