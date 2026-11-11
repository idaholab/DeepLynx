// src/features/records/components/AddEdgeModal.tsx

import React, { useState, useEffect } from "react";
import { Link } from "react-router-dom";
import {
  ArrowLeftIcon,
  ArrowRightIcon,
  ArrowTopRightOnSquareIcon,
  MagnifyingGlassIcon,
  PlusIcon,
  XMarkIcon,
} from "@heroicons/react/24/outline";
import SearchBar from "@/shared/components/SearchBar";
import { useLanguage } from "@/core/providers/Language";
import {
  createRelationship,
  getAllRelationships,
} from "@/shared/api/relationshipServices";
import type { RelationshipResponseDto } from "@/shared/types/responseDTOs";
import { useToast } from "@/core/providers/ToastProvider";
import { paths } from "@/core/router/paths";

// ============================================================================
// TYPE DEFINITIONS
// ============================================================================

export interface RecordSearchResult {
  id: number;
  name: string;
  description?: string;
  className?: string;
  classId?: number | null;
  dataSourceName?: string;
  originalId?: string;
  uri?: string;
}

interface AddEdgeModalProps {
  isOpen: boolean;
  onClose: () => void;
  currentRecord: {
    id: number;
    name?: string | null;
    description?: string | null;
    dataSourceName?: string;
    className?: string | null;
    classId?: number | null;
  };
  relationship: string;
  direction: "outgoing" | "incoming";
  projectId: number;
  organizationId: number;
  onSearchRecords: (
    query: string,
    option?: string,
  ) => Promise<RecordSearchResult[]>;
  onCreateRelationships: (data: {
    records: RecordSearchResult[];
    relationshipId: number;
    relationshipName: string;
    direction: "outgoing" | "incoming";
  }) => Promise<void>;
}

type RecordCardRecord = {
  id: number;
  name?: string | null;
  description?: string | null;
  className?: string | null;
  classId?: number | null;
  dataSourceName?: string;
};

// ============================================================================
// SUB-COMPONENTS
// ============================================================================

/**
 * RecordCard - Displays a record's basic information in a card format
 * Can be shown as a placeholder when no record is selected
 */
const RecordCard = ({
  record,
  isPlaceholder = false,
  t,
}: {
  record: RecordCardRecord | null;
  isPlaceholder?: boolean;
  t: { translations: Record<string, string> };
}) => {
  if (isPlaceholder) {
    return (
      <div className="flex min-h-[154px] items-center justify-center rounded-lg border border-dashed border-base-300 bg-base-200/30 p-4">
        <div className="text-center text-base-content/50">
          <MagnifyingGlassIcon className="mx-auto mb-2 h-9 w-9 opacity-30" />
          <p className="text-sm">{t.translations.SEARCH_AND_SELECT_RECORDS}</p>
        </div>
      </div>
    );
  }

  return (
    <div className="rounded-lg border border-primary/60 bg-primary/5 p-3">
      <div className="grid grid-cols-2 gap-x-4 gap-y-2 text-sm">
        <div className="col-span-2 min-w-0">
          <div className="text-[11px] uppercase tracking-wide text-base-content/50">
            {t.translations.NAME}
          </div>
          <div
            className="truncate font-semibold"
            title={record?.name ?? undefined}
          >
            {record?.name ?? t.translations.UNKNOWN}
          </div>
        </div>
        <div>
          <div className="text-[11px] uppercase tracking-wide text-base-content/50">
            {t.translations.RECORD_ID}
          </div>
          <div className="font-mono text-xs">{record?.id}</div>
        </div>
        <div className="min-w-0">
          <div className="text-[11px] uppercase tracking-wide text-base-content/50">
            {t.translations.CLASS}
          </div>
          <div className="truncate" title={record?.className ?? undefined}>
            {record?.className ??
              (record?.classId ? `#${record.classId}` : t.translations.UNKNOWN)}
          </div>
        </div>
        {record?.dataSourceName && (
          <div className="col-span-2 min-w-0">
            <div className="text-[11px] uppercase tracking-wide text-base-content/50">
              {t.translations.DATA_SOURCE}
            </div>
            <div className="truncate text-xs">{record.dataSourceName}</div>
          </div>
        )}
        {record?.description && (
          <div className="col-span-2 min-w-0">
            <div className="text-[11px] uppercase tracking-wide text-base-content/50">
              {t.translations.DESCRIPTION}
            </div>
            <div
              className="line-clamp-2 text-xs text-base-content/70"
              title={record.description}
            >
              {record.description}
            </div>
          </div>
        )}
      </div>
    </div>
  );
};

// ============================================================================
// MAIN COMPONENT
// ============================================================================

export default function AddEdgeModal({
  isOpen,
  onClose,
  currentRecord,
  relationship,
  direction,
  projectId,
  organizationId,
  onSearchRecords,
  onCreateRelationships,
}: AddEdgeModalProps) {
  const { t } = useLanguage();

  // ============================================================================
  // STATE MANAGEMENT
  // ============================================================================

  const { showToast } = useToast();

  // Search state
  const [searchTerm, setSearchTerm] = useState("");
  const [searchResults, setSearchResults] = useState<RecordSearchResult[]>([]);
  const [isSearching, setIsSearching] = useState(false);
  const [hasSearched, setHasSearched] = useState(false);

  // Selection state
  const [selectedRecords, setSelectedRecords] = useState<RecordSearchResult[]>(
    [],
  );
  const [selectedDirection, setSelectedDirection] = useState(direction);
  const [availableRelationships, setAvailableRelationships] = useState<
    RelationshipResponseDto[]
  >([]);
  const [selectedRelationshipId, setSelectedRelationshipId] = useState<
    number | null
  >(null);
  const [isLoadingRelationships, setIsLoadingRelationships] = useState(false);
  const [isCreatingRelationshipForm, setIsCreatingRelationshipForm] =
    useState(false);
  const [newRelationshipName, setNewRelationshipName] = useState("");
  const [isSavingNewRelationship, setIsSavingNewRelationship] = useState(false);

  // UI state
  const [isCreating, setIsCreating] = useState(false);

  // ============================================================================
  // EFFECTS
  // ============================================================================

  /**
   * Reset modal state when it closes or opens
   */
  useEffect(() => {
    if (!isOpen) {
      setSearchTerm("");
      setSearchResults([]);
      setSelectedRecords([]);
      setHasSearched(false);
      setAvailableRelationships([]);
      setSelectedRelationshipId(null);
    } else {
      setSelectedDirection(direction);
    }
  }, [isOpen, direction]);

  useEffect(() => {
    let cancelled = false;

    const loadRelationships = async () => {
      if (!isOpen || !projectId) return;

      try {
        setIsLoadingRelationships(true);
        const { items: data } = await getAllRelationships(projectId, true);

        if (cancelled) return;

        setAvailableRelationships(data);

        if (relationship) {
          const matchedRelationship = data.find(
            (item) => item.name === relationship,
          );
          setSelectedRelationshipId(matchedRelationship?.id ?? null);
        }
      } catch (error) {
        console.error("Error loading relationships for add-edge modal:", error);
        if (!cancelled) {
          setAvailableRelationships([]);
          setSelectedRelationshipId(null);
        }
      } finally {
        if (!cancelled) {
          setIsLoadingRelationships(false);
        }
      }
    };

    loadRelationships();

    return () => {
      cancelled = true;
    };
  }, [isOpen, projectId, relationship]);

  // ============================================================================
  // HANDLERS
  // ============================================================================

  /**
   * Handles search submission from SearchBar
   */
  const handleSearch = async (payload: { query: string; option?: string }) => {
    const { query, option } = payload;

    if (!query.trim()) {
      setSearchResults([]);
      setHasSearched(false);
      return;
    }

    setIsSearching(true);
    setHasSearched(true);

    try {
      const results = await onSearchRecords(query, option);
      const filteredResults = results.filter((r) => r.id !== currentRecord.id);
      setSearchResults(filteredResults);
    } catch (error) {
      console.error("Error searching records:", error);
      setSearchResults([]);
    } finally {
      setIsSearching(false);
    }
  };

  /**
   * Toggles a record's selection state
   */
  const handleToggleRecord = (record: RecordSearchResult) => {
    setSelectedRecords((prev) => {
      const isSelected = prev.some((r) => r.id === record.id);
      if (isSelected) {
        return prev.filter((r) => r.id !== record.id);
      }
      return [...prev, record];
    });
  };

  /**
   * Checks if a record is currently selected
   */
  const isRecordSelected = (recordId: number) => {
    return selectedRecords.some((r) => r.id === recordId);
  };

  const selectedRelationship = availableRelationships.find(
    (item) => item.id === selectedRelationshipId,
  );

  const hasClassMismatch = Boolean(
    selectedRelationship?.originId != null &&
    selectedRelationship.destinationId != null &&
    currentRecord.classId != null &&
    selectedRecords.some(
      (targetRecord) =>
        targetRecord.classId != null &&
        (selectedDirection === "outgoing"
          ? selectedRelationship.originId !== currentRecord.classId ||
            selectedRelationship.destinationId !== targetRecord.classId
          : selectedRelationship.originId !== targetRecord.classId ||
            selectedRelationship.destinationId !== currentRecord.classId),
    ),
  );

  /**
   * Creates relationships for all selected records
   */
  const handleCreate = async () => {
    if (!selectedRelationship) return;

    setIsCreating(true);
    try {
      await onCreateRelationships({
        records: selectedRecords,
        relationshipId: selectedRelationship.id,
        relationshipName: selectedRelationship.name,
        direction: selectedDirection,
      });
      onClose();
    } catch (error) {
      console.error("Error creating relationships:", error);
    } finally {
      setIsCreating(false);
    }
  };

  /**
   * Creates a new relationship inline and selects it
   */
  const handleCreateRelationshipInline = async () => {
    const name = newRelationshipName.trim();
    if (!name || !projectId) return;

    setIsSavingNewRelationship(true);

    try {
      const created = await createRelationship(projectId, { name });
      setAvailableRelationships((prev) => [...prev, created]);
      setSelectedRelationshipId(created.id);
      setNewRelationshipName("");
      setIsCreatingRelationshipForm(false);
      showToast(
        "success",
        t.translations.RELATIONSHIP_CREATED,
        "toast-top toast-center",
      );
    } catch (error) {
      console.error("Error creating relationship");
      showToast(
        "error",
        t.translations.FAILED_TO_CREATE_RELATIONSHIP,
        "toast-top toast-center",
      );
    } finally {
      setIsSavingNewRelationship(false);
    }
  };

  // ============================================================================
  // RENDER
  // ============================================================================

  if (!isOpen) return null;

  return (
    <div className="fixed inset-0 bg-black/50 flex items-center justify-center z-50 p-4">
      <div className="bg-base-100 rounded-lg shadow-xl max-w-5xl w-full max-h-[90vh] overflow-hidden flex flex-col">
        {/* ===== HEADER ===== */}
        <div className="border-b border-base-300/50 px-5 py-4">
          <div className="flex justify-between items-center">
            <div>
              <h3 className="text-xl font-semibold">
                {t.translations.ADD_EDGE}
              </h3>
              <p className="mt-1 text-xs text-base-content/60">
                {t.translations.RELATIONSHIP_MODAL_HELP}
              </p>
            </div>
            <button
              onClick={onClose}
              className="p-2 hover:bg-base-200 rounded-full transition-colors"
            >
              <XMarkIcon className="h-5 w-5" />
            </button>
          </div>
        </div>

        {/* ===== CONTENT ===== */}
        <div className="flex-1 overflow-y-auto p-5">
          <div className="grid grid-cols-[minmax(0,1fr)_auto_minmax(0,1fr)] gap-4 items-start">
            {/* ----- LEFT COLUMN: Current Record + Direction Control ----- */}
            <div className="space-y-4">
              <p className="text-sm font-medium text-base-content/70">
                {selectedDirection === "outgoing"
                  ? t.translations.FROM_
                  : t.translations.TO}
              </p>

              <RecordCard record={currentRecord} t={t} />

              {/* Relationship Metadata Panel */}
              <div className="border border-base-300/50 rounded-lg p-4 bg-base-200/30">
                <h4 className="font-semibold text-sm mb-3">
                  {t.translations.RELATIONSHIP_DETAILS}
                </h4>

                {/* Direction Selector */}
                <div className="mb-3">
                  <label className="block text-xs text-base-content/70 mb-1">
                    {t.translations.DIRECTION}
                  </label>
                  <div className="flex gap-2">
                    <button
                      onClick={() => setSelectedDirection("outgoing")}
                      className={`flex-1 px-3 py-2 rounded-lg text-sm font-medium transition-colors ${
                        selectedDirection === "outgoing"
                          ? "bg-primary text-primary-content"
                          : "bg-base-100 border border-base-300 text-base-content/70 hover:bg-base-200"
                      }`}
                    >
                      <ArrowRightIcon className="h-4 w-4 inline mr-1" />
                      {t.translations.OUTGOING}
                    </button>
                    <button
                      onClick={() => setSelectedDirection("incoming")}
                      className={`flex-1 px-3 py-2 rounded-lg text-sm font-medium transition-colors ${
                        selectedDirection === "incoming"
                          ? "bg-primary text-primary-content"
                          : "bg-base-100 border border-base-300 text-base-content/70 hover:bg-base-200"
                      }`}
                    >
                      <ArrowLeftIcon className="h-4 w-4 inline mr-1" />
                      {t.translations.INCOMING}
                    </button>
                  </div>
                </div>

                <div>
                  <label className="block text-xs text-base-content/60 mb-1">
                    {t.translations.RELATIONSHIP}
                  </label>
                  <div className="flex gap-2">
                    <select
                      className="select select-bordered w-full"
                      value={selectedRelationshipId ?? ""}
                      onChange={(event) =>
                        setSelectedRelationshipId(
                          event.target.value
                            ? Number(event.target.value)
                            : null,
                        )
                      }
                      disabled={isLoadingRelationships}
                    >
                      <option value="">
                        {isLoadingRelationships
                          ? t.translations.LOADING
                          : t.translations.SELECT_RELATIONSHIP}
                      </option>
                      {availableRelationships.map((item) => (
                        <option key={item.id} value={item.id}>
                          {item.name}
                        </option>
                      ))}
                    </select>
                    <div
                      className="tooltip tooltip-bottom tooltip-primary text-xs"
                      data-tip={t.translations.ADD_EDGE}
                    >
                      <button
                        type="button"
                        onClick={() =>
                          setIsCreatingRelationshipForm((prev) => !prev)
                        }
                        className="btn btn-outline btn-square flex-shrink-0"
                      >
                        <PlusIcon className="size-6" />
                      </button>
                    </div>
                  </div>

                  {/* Inline create form */}
                  {isCreatingRelationshipForm && (
                    <div className="mt-2 flex gap-2">
                      <input
                        type="text"
                        className="input input-bordered input-sm w-full"
                        placeholder={t.translations.RELATIONSHIP_NAME}
                        value={newRelationshipName}
                        onChange={(e) => setNewRelationshipName(e.target.value)}
                      />
                      <button
                        type="button"
                        onClick={handleCreateRelationshipInline}
                        disabled={
                          !newRelationshipName.trim() || isSavingNewRelationship
                        }
                        className="btn bg-primary text-primary-content btn-sm flex-shrink-0"
                      >
                        {isSavingNewRelationship ? (
                          <span className="loading loading-spinner loading-sm" />
                        ) : (
                          t.translations.CREATE
                        )}
                      </button>
                    </div>
                  )}
                  <div
                    className="tooltip tooltip-right tooltip-primary text-xs mt-2 text-primary"
                    data-tip={t.translations.RELATIONSHIP_SCHEMA_TOOLTIP}
                  >
                    <Link
                      to={`${paths.dataSchema({ orgId: organizationId, projectId })}?tab=relationships`}
                      className="inline-flex items-center gap-1 text-xs text-primary hover:underline"
                    >
                      {t.translations.CLASSES_AND_RELATIONSHIPS}{" "}
                      <ArrowTopRightOnSquareIcon className="size-3" />
                    </Link>
                  </div>
                  {hasClassMismatch && (
                    <div className="alert alert-warning mt-3 items-start text-sm">
                      <span>
                        <strong>
                          {t.translations.RELATIONSHIP_CLASS_MISMATCH}
                        </strong>{" "}
                        {t.translations.RELATIONSHIP_CLASS_MISMATCH_HELP}
                      </span>
                    </div>
                  )}
                </div>
              </div>
            </div>

            {/* ----- MIDDLE COLUMN: Relationship Arrow ----- */}
            <div className="flex flex-col items-center justify-center pt-12">
              {selectedDirection === "outgoing" ? (
                <ArrowRightIcon className="h-10 w-10 text-primary" />
              ) : (
                <ArrowLeftIcon className="h-10 w-10 text-primary" />
              )}
              {/* TODO: Add relationship type selector when backend supports filtering by direction */}
            </div>

            {/* ----- RIGHT COLUMN: Record Search & Selection ----- */}
            <div>
              <div className="text-sm font-medium text-base-content/70 mb-3">
                {selectedDirection === "outgoing"
                  ? t.translations.TO
                  : t.translations.FROM}{" "}
                {selectedRecords.length > 0 && (
                  <span className="text-primary">
                    ({selectedRecords.length} {t.translations.SELECTED})
                  </span>
                )}
              </div>

              <div className="space-y-3">
                {/* Selected Records Display */}
                {selectedRecords.length > 0 && (
                  <div className="border-2 border-primary rounded-lg p-3 bg-primary/10 max-h-64 overflow-y-auto">
                    <div className="flex justify-between items-center mb-2">
                      <div className="text-xs font-semibold text-base-content/70">
                        {t.translations.SELECTED_RECORDS}
                      </div>
                      <button
                        onClick={() => setSelectedRecords([])}
                        className="text-xs text-red-600 hover:underline"
                      >
                        {t.translations.CLEAR_ALL}
                      </button>
                    </div>
                    <div className="space-y-2">
                      {selectedRecords.map((record) => (
                        <div
                          key={record.id}
                          className="flex items-start justify-between gap-2 p-2 bg-base-100 rounded border border-primary/30"
                        >
                          <div className="flex-1 min-w-0">
                            <div className="font-medium text-sm truncate">
                              {record.name}
                            </div>
                            <div className="text-xs text-base-content/60">
                              {record.className && `${record.className} • `}
                              {record.dataSourceName}
                            </div>
                          </div>
                          <button
                            onClick={() => handleToggleRecord(record)}
                            className="p-1 hover:bg-base-200 rounded-full flex-shrink-0"
                          >
                            <XMarkIcon className="h-3 w-3" />
                          </button>
                        </div>
                      ))}
                    </div>
                  </div>
                )}

                {/* Placeholder when nothing selected */}
                {selectedRecords.length === 0 && (
                  <RecordCard record={null} isPlaceholder t={t} />
                )}

                {/* Search Section */}
                <div>
                  <SearchBar
                    placeholder={t.translations.SEARCH_FOR_RECORDS}
                    value={searchTerm}
                    onChange={(e) => setSearchTerm(e.target.value)}
                    onSubmit={handleSearch}
                    aditionalFilters={false}
                  />

                  {/* Loading State */}
                  {isSearching && (
                    <div className="border border-base-300/50 rounded-lg p-4 text-center mt-2">
                      <div className="loading loading-spinner loading-md"></div>
                      <p className="text-sm text-base-content/60 mt-2">
                        {t.translations.SEARCHING}
                      </p>
                    </div>
                  )}

                  {/* No Results State */}
                  {!isSearching &&
                    hasSearched &&
                    searchResults.length === 0 && (
                      <div className="border border-base-300/50 rounded-lg p-4 text-center mt-2">
                        <p className="text-sm text-base-content/60">
                          {t.translations.NO_RECORDS_FOUND}
                        </p>
                      </div>
                    )}

                  {/* Search Results List */}
                  {!isSearching && searchResults.length > 0 && (
                    <div className="border border-base-300/50 rounded-lg max-h-64 overflow-y-auto mt-2">
                      {searchResults.map((record) => {
                        const selected = isRecordSelected(record.id);
                        return (
                          <button
                            key={record.id}
                            onClick={() => handleToggleRecord(record)}
                            className={`w-full text-left p-3 border-b border-base-300/50 last:border-b-0 hover:bg-base-200 transition-colors ${
                              selected ? "bg-primary/10" : ""
                            }`}
                          >
                            <div className="flex items-center justify-between">
                              <div className="flex-1">
                                <div className="font-medium text-sm">
                                  {record.name}
                                </div>
                                <div className="text-xs text-base-content/60">
                                  {record.className && `${record.className} • `}
                                  {record.dataSourceName ||
                                    `${t.translations.ID_LABEL} ${record.id}`}
                                </div>
                                {record.description && (
                                  <div className="text-xs text-base-content/50 mt-1 line-clamp-1">
                                    {record.description}
                                  </div>
                                )}
                              </div>
                              {selected && (
                                <div className="px-2 py-1 bg-primary text-primary-content text-xs rounded ml-2">
                                  ✓
                                </div>
                              )}
                            </div>
                          </button>
                        );
                      })}
                    </div>
                  )}
                </div>
              </div>
            </div>
          </div>
        </div>

        {/* ===== FOOTER ===== */}
        <div className="flex justify-end gap-2 border-t border-base-300/50 px-5 py-4">
          <button
            onClick={onClose}
            disabled={isCreating}
            className="btn btn-ghost disabled:opacity-50"
          >
            {t.translations.CANCEL}
          </button>
          <button
            disabled={
              selectedRecords.length === 0 ||
              isCreating ||
              selectedRelationshipId == null
            }
            onClick={handleCreate}
            className="btn bg-primary text-primary-content disabled:cursor-not-allowed"
          >
            {isCreating ? (
              <>
                <span className="loading loading-spinner loading-sm mr-2"></span>
                {t.translations.CREATING}
              </>
            ) : (
              <>
                {t.translations.CREATE}{" "}
                {selectedRecords.length > 1 ? `${selectedRecords.length} ` : ""}
                {selectedRecords.length > 1
                  ? t.translations.RELATIONSHIPS
                  : t.translations.RELATIONSHIP}
              </>
            )}
          </button>
        </div>
      </div>
    </div>
  );
}
