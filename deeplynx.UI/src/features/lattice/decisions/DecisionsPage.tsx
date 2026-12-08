"use client";

import React, { useCallback, useEffect, useRef, useState } from "react";
import { useRouter } from "next/navigation";
import {
  ArrowRightIcon,
  ArrowTopRightOnSquareIcon,
  CheckCircleIcon,
  ChevronDownIcon,
  ChevronUpIcon,
  PencilIcon,
  XCircleIcon,
  XMarkIcon
} from "@heroicons/react/24/outline";
import ConfirmUnattachLabelModal from "@/features/records/components/ConfirmUnattachLabelModal";
import PropertyTable from "@/shared/components/PropertyTable";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import {
  getExtractionStaging,
  listExtractions,
  promoteExtraction,
  rejectExtraction,
  renameExtractionClass,
  renameExtractionRecord,
  renameExtractionRelationship,
  triggerLatticeExtraction,
  updateExtractionClassProperties,
  updateExtractionEdgeProperties,
  updateExtractionRecordProperties,
  updateExtractionRelationshipProperties,
  updateExtractionRecordLabels
} from "@/shared/api/latticeServices";
import {
  ExtractionListItemDTO,
  ExtractionStagingResponseDTO,
  StagedClassDTO,
  StagedEdgeDTO,
  StagedRecordDTO,
  StagedRelationshipDTO,
  RecordLabelDTO
} from "@/shared/types/latticeDTOs";
import toast from "react-hot-toast";
import { useLanguage } from "@/core/providers/Language";
import { BetaBadge } from "@/shared/components/BetaBadge";
import { isInsightHidden } from "@/shared/lib/featureFlags";
import { useLocalPagination } from "@/shared/hooks/useLocalPagination";
import PaginationControls from "@/shared/components/PaginationControls";
import { getRecord } from "@/shared/api/recordServices";
import { TriggerLatticeExtractionMode } from "@/shared/types/requestDTOs";
import OntologicalGuide from "@/shared/components/OntologicalGuide";

type DetailTab = "records" | "classes" | "edges" | "relationships";
type LatticeItemType = "class" | "record" | "relationship" | "edge";
type ValidationDisplayTranslations = {
  LATTICE_VALID_LABEL: string;
  LATTICE_NOVEL_DISCOVERY_LABEL: string;
  LATTICE_SUGGESTED_SCHEMA_ADDITION_LABEL: string;
  LATTICE_SUGGESTED_CLASS_EXPLANATION: string;
  LATTICE_SUGGESTED_RECORD_EXPLANATION: string;
  LATTICE_SUGGESTED_RELATIONSHIP_EXPLANATION: string;
  LATTICE_SUGGESTED_EDGE_EXPLANATION: string;
};
type Translations = ReturnType<typeof useLanguage>["t"]["translations"];

const NOT_RUNNING_STATUSES = ["complete", "failed", "promoted", "rejected", "partially_promoted"];

function getValidationDisplayMetadata(
  itemType: LatticeItemType,
  status: string,
  translations: ValidationDisplayTranslations,
) {
  if (status === "valid") {
    return {
      label: status,
      explanation: null,
      badgeClass: "badge-success",
    };
  }

  if (status === "novel_discovery") {
    return {
      label: status,
      explanation: null,
      badgeClass: "badge-warning",
    };
  }

  if (status === "invalid_schema") {
    const explanations: Record<LatticeItemType, string> = {
      class: translations.LATTICE_SUGGESTED_CLASS_EXPLANATION,
      record: translations.LATTICE_SUGGESTED_RECORD_EXPLANATION,
      relationship: translations.LATTICE_SUGGESTED_RELATIONSHIP_EXPLANATION,
      edge: translations.LATTICE_SUGGESTED_EDGE_EXPLANATION,
    };

    return {
      label: "schema_addition",
      explanation: explanations[itemType],
      badgeClass: "bg-[oklch(68%_0.13_224)] text-white border-[oklch(68%_0.13_224)]",
    };
  }

  return {
    label: status,
    explanation: null,
    badgeClass: "badge-outline",
  };
}

function extractionStatusBadgeClass(status: string) {
  if (status === "complete") return "badge-success";
  if (status === "promoted") return "badge-primary";
  if (status === "failed" || status === "rejected") return "badge-error";
  if (status === "running") return "badge-info";
  return "badge-warning";
}

function statusLabel(
  status: string,
  translations: { LATTICE_APPROVED_STATUS: string },
) {
  if (status === "promoted") return translations.LATTICE_APPROVED_STATUS;
  return status;
}

/**
 * Pulls a human-readable message out of an Axios error the same way everywhere: prefer the API's
 * ProblemDetails-style body (message/detail/title/errors), then fall back to the error's own message,
 * then to a caller-supplied default.
 */
function extractApiErrorMessage(error: unknown, fallback: string): string {
  const data = (error as { response?: { data?: any } })?.response?.data;
  const message = (error as { message?: string })?.message;

  return (
    data?.message ??
    data?.detail ??
    data?.title ??
    (Array.isArray(data?.errors) ? data.errors.join("\n") : undefined) ??
    (typeof data === "string" ? data : undefined) ??
    message ??
    fallback
  );
}

function isConflict(error: unknown): boolean {
  return (error as { response?: { status?: number } })?.response?.status === 409;
}

// Backend lock rules (mirrors LatticeExtractionBusiness.Editing.cs): a staged item can no longer be
// renamed or edited once it's promoted, rejected, or already matched to an existing project item.
function isClassLocked(cls: StagedClassDTO): boolean {
  return !!cls.promoted_id || cls.rejected || !!cls.ontology_class_id;
}
function isRelationshipLocked(rel: StagedRelationshipDTO): boolean {
  return !!rel.promoted_id || rel.rejected || !!rel.ontology_relationship_id;
}
function isRecordLocked(record: StagedRecordDTO): boolean {
  return !!record.promoted_id || record.rejected || !!record.deeplynx_record_id;
}
function isEdgeLocked(edge: StagedEdgeDTO): boolean {
  return !!edge.promoted_id || edge.rejected;
}

function EmptyState({ message }: { message: string }) {
  return (
    <div className="rounded-2xl border border-dashed border-base-300 bg-base-100 p-5 text-sm text-base-content/65">
      {message}
    </div>
  );
}

function parseAttributes(raw: string | null): Record<string, unknown> | null {
  if (!raw) return null;
  try {
    return JSON.parse(raw);
  } catch {
    return null;
  }
}

/**
 * Inline "click the pencil, edit the text, confirm/cancel" control used for renaming staged classes,
 * relationships, and records. Classes/relationships can collide with an existing project item on
 * rename — in that case `onRename` rejects with a 409 and this shows a merge confirmation inline
 * rather than silently failing or needing a second trip through a modal.
 */
function EditableName({
  value,
  canEdit,
  onRename,
  t,
}: {
  value: string;
  canEdit: boolean;
  onRename: (newName: string, confirmMerge: boolean) => Promise<void>;
  t: Translations;
}) {
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState(value);
  const [saving, setSaving] = useState(false);
  const [conflictMessage, setConflictMessage] = useState<string | null>(null);

  useEffect(() => {
    if (!editing) setDraft(value);
  }, [value, editing]);

  const submit = async (confirmMerge: boolean) => {
    const trimmed = draft.trim();
    if (!trimmed) {
      toast.error(t.LATTICE_NAME_REQUIRED);
      return;
    }

    setSaving(true);
    try {
      await onRename(trimmed, confirmMerge);
      setEditing(false);
      setConflictMessage(null);
      toast.success(t.LATTICE_RENAME_SUCCESS_TOAST);
    } catch (error) {
      if (isConflict(error)) {
        setConflictMessage(extractApiErrorMessage(error, t.LATTICE_RENAME_FAILED));
      } else {
        toast.error(extractApiErrorMessage(error, t.LATTICE_RENAME_FAILED));
      }
    } finally {
      setSaving(false);
    }
  };

  if (!editing) {
    return (
      <span className="inline-flex min-w-0 items-center gap-1.5">
        <span className="break-words">{value}</span>
        {canEdit && (
          <button
            type="button"
            title={t.LATTICE_RENAME}
            aria-label={t.LATTICE_RENAME}
            className="shrink-0 p-0.5 text-base-content/40 transition-colors hover:text-primary"
            onClick={(e) => {
              e.stopPropagation();
              setDraft(value);
              setEditing(true);
            }}
          >
            <PencilIcon className="size-4" />
          </button>
        )}
      </span>
    );
  }

  return (
    <span
      className="inline-flex flex-col items-start gap-2"
      onClick={(e) => e.stopPropagation()}
    >
      <span className="inline-flex items-center gap-1">
        <input
          type="text"
          value={draft}
          autoFocus
          disabled={saving}
          onChange={(e) => setDraft(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") void submit(false);
            if (e.key === "Escape") {
              setEditing(false);
              setConflictMessage(null);
            }
          }}
          className="input input-xs input-bordered"
        />
        <button
          type="button"
          disabled={saving}
          onClick={() => void submit(false)}
          aria-label={t.SAVE}
        >
          {saving ? (
            <span className="loading loading-spinner loading-xs" />
          ) : (
            <CheckCircleIcon className="size-5 text-success" />
          )}
        </button>
        <button
          type="button"
          disabled={saving}
          onClick={() => {
            setEditing(false);
            setConflictMessage(null);
          }}
          aria-label={t.CANCEL}
        >
          <XCircleIcon className="size-5 text-error" />
        </button>
      </span>

      {conflictMessage && (
        <div className="alert alert-warning max-w-sm flex-col items-start gap-2 py-2 px-3 text-xs">
          <p>{conflictMessage}</p>
          <div className="flex gap-2">
            <button
              type="button"
              className="btn btn-warning btn-xs"
              disabled={saving}
              onClick={() => void submit(true)}
            >
              {t.LATTICE_MERGE_CONFLICT_CONFIRM}
            </button>
            <button
              type="button"
              className="btn btn-ghost btn-xs"
              disabled={saving}
              onClick={() => setConflictMessage(null)}
            >
              {t.CANCEL}
            </button>
          </div>
        </div>
      )}
    </span>
  );
}

/**
 * Inline "add a new key/value pair" form shown in place of the empty-state message when a staged
 * item has no properties yet — AttributesPanel's per-row edit can only change existing keys, so this
 * is the only way to put properties on an item that started with none.
 */
function AddPropertyForm({
  onSave,
  onDone,
}: {
  onSave: (next: Record<string, unknown>) => Promise<void>;
  onDone?: () => void;
}) {
  const { t } = useLanguage();
  const [rows, setRows] = useState<{ key: string; value: string }[]>([{ key: "", value: "" }]);
  const [saving, setSaving] = useState(false);

  const updateRow = (index: number, field: "key" | "value", val: string) => {
    setRows((prev) => prev.map((row, i) => (i === index ? { ...row, [field]: val } : row)));
  };

  const addRow = () => setRows((prev) => [...prev, { key: "", value: "" }]);

  const removeRow = (index: number) =>
    setRows((prev) => (prev.length === 1 ? prev : prev.filter((_, i) => i !== index)));

  const handleSave = async () => {
    const properties: Record<string, string> = {};
    for (const row of rows) {
      const key = row.key.trim();
      if (!key) continue;
      properties[key] = row.value;
    }

    if (Object.keys(properties).length === 0) {
      toast.error(t.translations.LATTICE_PROPERTY_KEY_REQUIRED);
      return;
    }

    setSaving(true);
    try {
      await onSave(properties);
      setRows([{ key: "", value: "" }]);
      onDone?.();
    } catch {
      // Errors are surfaced via toast inside onSave; nothing further to do here.
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="mt-2 flex flex-col gap-2 m-2">
      {rows.map((row, index) => (
        <div key={index} className="flex flex-wrap items-center gap-2">
          <input
            type="text"
            placeholder={t.translations.LATTICE_PROPERTY_KEY_PLACEHOLDER}
            value={row.key}
            disabled={saving}
            onChange={(e) => updateRow(index, "key", e.target.value)}
            className="input input-sm input-bordered w-40"
          />
          <input
            type="text"
            placeholder={t.translations.LATTICE_PROPERTY_VALUE_PLACEHOLDER}
            value={row.value}
            disabled={saving}
            onChange={(e) => updateRow(index, "value", e.target.value)}
            className="input input-sm input-bordered min-w-[10rem] flex-1"
          />
          <button
            type="button"
            className="btn btn-ghost btn-xs"
            disabled={saving || rows.length === 1}
            onClick={() => removeRow(index)}
            aria-label={t.translations.CANCEL}
          >
            <XCircleIcon className="size-4" />
          </button>
        </div>
      ))}

      <div className="mt-1 flex gap-2">
        <button type="button" className="btn btn-outline btn-xs" disabled={saving} onClick={addRow}>
          + {t.translations.LATTICE_ADD_PROPERTY}
        </button>
        <button type="button" className="btn btn-primary btn-xs" disabled={saving} onClick={() => void handleSave()}>
          {saving ? <span className="loading loading-spinner loading-xs" /> : null}
          {t.translations.SAVE}
        </button>
      </div>
    </div>
  );
}

/**
 * Expandable, per-field-editable view of a staged item's free-form `attributes` JSON blob. Shared by
 * records, classes, relationships, and edges now that all four expose the field. Edits are
 * full-replace under the hood (the API has no PATCH-a-single-key semantics) — each field edit merges
 * the new value into a local copy of the object and resubmits the whole thing.
 */
function AttributesPanel({
  rawAttributes,
  canEdit,
  onSave,
  title,
  emptyMessage,
}: {
  rawAttributes: string | null;
  canEdit: boolean;
  onSave: (next: Record<string, unknown>) => Promise<void>;
  title: string;
  emptyMessage: string;
}) {
  const { t } = useLanguage();
  const attrs = parseAttributes(rawAttributes);
  const entries = attrs
    ? Object.entries(attrs).filter(([key]) => key.toLowerCase() !== "tags")
    : [];
  const [showAddForm, setShowAddForm] = useState(false);

  // Adding a property always merges into whatever's already there (an empty object when there's
  // nothing yet) — the API only supports full-replace, so this is the one place that builds the
  // merged payload for both the empty-state and populated-state "add" paths.
  const handleAddProperties = (newProps: Record<string, unknown>) =>
    onSave({ ...(attrs ?? {}), ...newProps });

  if (!attrs || entries.length === 0) {
    return (
      <div className="px-1 py-2">
        <p className="text-sm italic text-base-content/50 px-2">{emptyMessage}</p>
        {canEdit && <AddPropertyForm onSave={handleAddProperties} />}
      </div>
    );
  }

  const rows = entries.map(([key, value]) => {
    const label = key
      .split("_")
      .map((w) => w.charAt(0).toUpperCase() + w.slice(1))
      .join(" ");

    return {
      label,
      value: typeof value === "object" ? JSON.stringify(value) : String(value ?? ""),
      editable: canEdit,
      onEdit: canEdit
        ? (newValue: string) => {
          void onSave({ ...attrs, [key]: newValue }).catch(() => {
            // Errors are surfaced via toast inside onSave; nothing further to do here.
          });
        }
        : undefined,
    };
  });

  return (
    <div className="border-t border-base-300 px-4 py-5">
      <PropertyTable title={title} rows={rows} />
      {Array.isArray((attrs as Record<string, unknown>).tags) && (
        <div className="mt-4 border-t border-base-300 px-4 py-5">
          <h3 className="text-lg font-bold">{t.translations.TAGS}</h3>
          <div className="mt-2 flex flex-wrap gap-2">
            {((attrs as Record<string, unknown>).tags as unknown[]).map((tag, index) => (
              <span
                key={index}
                className="inline-block rounded-full bg-blue-100 px-2.5 py-0.5 text-xs font-medium text-blue-800"
              >
                {String(tag)}
              </span>
            ))}
          </div>
        </div>
      )}
      {canEdit && (
        <div className="mt-4 border-t border-base-300 pt-4">
          {showAddForm ? (
            <AddPropertyForm onSave={handleAddProperties} onDone={() => setShowAddForm(false)} />
          ) : (
            <button
              type="button"
              className="btn btn-outline btn-xs"
              onClick={() => setShowAddForm(true)}
            >
              + {t.translations.LATTICE_ADD_PROPERTY}
            </button>
          )}
        </div>
      )}
    </div>
  );
}

function LabelsPanel({
  labels,
  canEdit,
  onRemove,
}: {
  labels: RecordLabelDTO[];
  canEdit: boolean;
  onRemove: (labelId: number) => Promise<void>;
}) {
  const { t } = useLanguage();
  const [labelPendingRemoval, setLabelPendingRemoval] = useState<RecordLabelDTO | null>(null);
  const [removing, setRemoving] = useState(false);

  const confirmRemove = async () => {
    if (!labelPendingRemoval) return;
    setRemoving(true);
    try {
      await onRemove(labelPendingRemoval.id);
    } finally {
      setRemoving(false);
      setLabelPendingRemoval(null);
    }
  };

  return (
    <div className="border-t border-base-300 px-4 py-5">
      <h3 className="text-lg font-bold">{t.translations.LATTICE_LABELS_TITLE}</h3>

      {labels.length === 0 ? (
        <p className="mt-2 text-sm italic text-base-content/50">{t.translations.LATTICE_NO_LABELS}</p>
      ) : (
        <div className="mt-2 space-y-2">
          {labels.map((label) => (
            <div
              key={label.id}
              className="flex items-center justify-between gap-3 rounded-lg bg-base-200/60 px-3 py-1.5 hover:bg-base-200"
            >
              <span className="badge badge-secondary badge-outline badge-sm">{label.name}</span>
              {canEdit && (
                <button
                  type="button"
                  className="btn btn-ghost btn-xs gap-1 text-error"
                  onClick={() => setLabelPendingRemoval(label)}
                >
                  <XMarkIcon className="size-3" />
                  <span className="hidden sm:inline">{t.translations.REMOVE}</span>
                </button>
              )}
            </div>
          ))}
        </div>
      )}

      <ConfirmUnattachLabelModal
        isOpen={!!labelPendingRemoval}
        labelName={labelPendingRemoval?.name ?? ""}
        loading={removing}
        onClose={() => setLabelPendingRemoval(null)}
        onConfirm={() => void confirmRemove()}
      />
    </div>
  );
}

/** Small chevron toggle for the class/relationship/edge cards, which (unlike RecordCard) aren't a single big click target. */
function ExpandToggle({
  expanded,
  onToggle,
}: {
  expanded: boolean;
  onToggle: () => void;
}) {
  return (
    <button
      type="button"
      className="shrink-0 rounded p-1 text-base-content/50 transition-colors hover:bg-base-300 hover:text-base-content"
      onClick={(e) => {
        e.stopPropagation();
        onToggle();
      }}
    >
      {expanded ? <ChevronUpIcon className="size-5" /> : <ChevronDownIcon className="size-5" />}
    </button>
  );
}

function DecisionButtons({
  isApproved,
  isRejected,
  onToggle,
}: {
  isApproved: boolean;
  isRejected: boolean;
  onToggle: (action: "approve" | "reject") => void;
}) {
  return (
    <div className="join flex-shrink-0" onClick={(e) => e.stopPropagation()}>
      <button
        type="button"
        className={`btn join-item btn-xs ${isApproved ? "btn-success" : "btn-outline btn-success"
          }`}
        onClick={() => onToggle("approve")}
      >
        <CheckCircleIcon className="size-4" />
        Approve
      </button>
      <button
        type="button"
        className={`btn join-item btn-xs ${isRejected ? "btn-error" : "btn-outline btn-error"
          }`}
        onClick={() => onToggle("reject")}
      >
        <XCircleIcon className="size-4" />
        Reject
      </button>
    </div>
  );
}

function ValidationBadge({
  itemType,
  status,
}: {
  itemType: LatticeItemType;
  status: string | null;
}) {
  const { t } = useLanguage();

  if (!status) return null;

  const display = getValidationDisplayMetadata(
    itemType,
    status,
    t.translations,
  );

  return <span className={`badge ${display.badgeClass}`}>{display.label}</span>;
}

function ValidationExplanation({
  itemType,
  status,
}: {
  itemType: LatticeItemType;
  status: string | null;
}) {
  const { t } = useLanguage();

  if (!status) return null;

  const display = getValidationDisplayMetadata(
    itemType,
    status,
    t.translations,
  );

  if (!display.explanation) return null;

  return (
    <p className="mt-2 text-xs text-base-content/65">{display.explanation}</p>
  );
}

function RecordCard({
  record,
  isApproved,
  isRejected,
  onToggle,
  locked,
  editingEnabled,
  onRename,
  onUpdateProperties,
  onRemoveLabel
}: {
  record: StagedRecordDTO;
  isApproved: boolean;
  isRejected: boolean;
  onToggle: (action: "approve" | "reject") => void;
  locked: boolean;
  editingEnabled: boolean;
  onRename: (newName: string, confirmMerge: boolean) => Promise<void>;
  onUpdateProperties: (next: Record<string, unknown>) => Promise<void>;
  onRemoveLabel: (labelId: number) => Promise<void>;
}) {
  const { t } = useLanguage();
  const [expanded, setExpanded] = useState(false);
  const canEdit = editingEnabled && !locked;

  return (
    <section className="rounded-2xl border border-base-300 bg-base-100 shadow-sm">
      {/* A div rather than a <button>: the header contains its own buttons (rename, approve/reject) */}
      <div
        role="button"
        tabIndex={0}
        aria-expanded={expanded}
        className="flex w-full cursor-pointer flex-wrap items-center justify-between gap-3 px-4 py-4 text-left"
        onClick={() => setExpanded((prev) => !prev)}
        onKeyDown={(e) => {
          // Ignore keys pressed inside nested controls (e.g. typing in the rename input)
          if (e.target !== e.currentTarget) return;
          if (e.key === "Enter" || e.key === " ") {
            e.preventDefault();
            setExpanded((prev) => !prev);
          }
        }}
      >
        <div className="flex w-full flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
          <div className="min-w-0 flex-1">
            <div className="flex flex-wrap items-center gap-2">
              <p className="text-lg font-semibold break-words">
                <EditableName value={record.name} canEdit={canEdit} onRename={onRename} t={t.translations} />
              </p>

              <span className="badge badge-outline">{t.translations.ID_LABEL}{record.id}</span>

              {record.class_name && (
                <span className="badge badge-outline">{record.class_name}</span>
              )}

              <ValidationBadge itemType="record" status={record.validation_status} />
            </div>

            {record.description && (
              <p className="mt-1 text-sm text-base-content/70">{record.description}</p>
            )}

            <ValidationExplanation itemType="record" status={record.validation_status} />

            <div className="mt-2 flex flex-wrap gap-2 text-xs text-base-content/60">
              <div
                className="tooltip flex items-center"
                data-tip={t.translations.LATTICE_HELP_SCORE_DESC}
              >
                <span className="rounded-full bg-base-200 px-3 py-1">
                  {t.translations.LATTICE_SCORE}: {(record.ensemble_score * 100).toFixed(0)}%
                </span>
              </div>

              <div className="tooltip flex items-center" data-tip={t.translations.LATTICE_HELP_FREQUENCY_DESC}>
                <span className="rounded-full bg-base-200 px-3 py-1">
                  {t.translations.LATTICE_FREQUENCY}: {record.frequency}
                </span>
              </div>
            </div>
          </div>

          <div className="flex justify-end sm:ml-4 shrink-0">
            {record.promoted_id ? (
              <span className="badge badge-success badge-outline">
                {t.translations.LATTICE_APPROVED}
              </span>
            ) : record.rejected ? (
              <span className="badge badge-error badge-outline">
                {t.translations.LATTICE_REJECTED}
              </span>
            ) : (
              <DecisionButtons
                isApproved={isApproved}
                isRejected={isRejected}
                onToggle={onToggle}
              />
            )}
          </div>
        </div>

        {expanded ? (
          <ChevronUpIcon className="size-5 shrink-0" />
        ) : (
          <ChevronDownIcon className="size-5 shrink-0" />
        )}
      </div>

      {expanded ? (
        <>
          <LabelsPanel labels={record.labels} canEdit={canEdit} onRemove={onRemoveLabel} />
          <AttributesPanel
            rawAttributes={record.attributes}
            canEdit={canEdit}
            onSave={onUpdateProperties}
            title={t.translations.LATTICE_PROPERTIES_TITLE}
            emptyMessage={t.translations.LATTICE_NO_PROPERTIES}
          />
        </>
      ) : null}
    </section>
  );
}

function ClassCard({
  cls,
  isApproved,
  isRejected,
  onToggle,
  locked,
  editingEnabled,
  onRename,
  onUpdateProperties,
}: {
  cls: StagedClassDTO;
  isApproved: boolean;
  isRejected: boolean;
  onToggle: (action: "approve" | "reject") => void;
  locked: boolean;
  editingEnabled: boolean;
  onRename: (newName: string, confirmMerge: boolean) => Promise<void>;
  onUpdateProperties: (next: Record<string, unknown>) => Promise<void>;
}) {
  const { t } = useLanguage();
  const [expanded, setExpanded] = useState(false);
  const canEdit = editingEnabled && !locked;

  return (
    <div className="rounded-2xl border border-base-300 bg-base-200/50 p-4">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <p className="font-semibold break-words">
              <EditableName value={cls.name} canEdit={canEdit} onRename={onRename} t={t.translations} />
            </p>

            <span className="badge badge-outline">{t.translations.ID_LABEL}{cls.id}</span>

            <ValidationBadge itemType="class" status={cls.validation_status} />
          </div>

          <ValidationExplanation itemType="class" status={cls.validation_status} />

          {cls.ontology_class_id && (
            <p className="mt-2 text-xs text-base-content/60">
              {t.translations.LATTICE_EXISTING_CLASS_ID} {cls.ontology_class_id}
            </p>
          )}
        </div>

        <div className="flex items-start gap-1 sm:ml-4 shrink-0">
          <div className="flex justify-end">
            {cls.ontology_class_id ? (
              <span className="badge badge-info badge-outline">
                {t.translations.LATTICE_ALREADY_IN_PROJECT}
              </span>
            ) : cls.promoted_id ? (
              <span className="badge badge-success badge-outline">
                {t.translations.LATTICE_APPROVED}
              </span>
            ) : cls.rejected ? (
              <span className="badge badge-error badge-outline">
                {t.translations.LATTICE_REJECTED}
              </span>
            ) : (
              <DecisionButtons
                isApproved={isApproved}
                isRejected={isRejected}
                onToggle={onToggle}
              />
            )}
          </div>
          <ExpandToggle expanded={expanded} onToggle={() => setExpanded((prev) => !prev)} />
        </div>
      </div>

      {expanded ? (
        <AttributesPanel
          rawAttributes={cls.properties}
          canEdit={canEdit}
          onSave={onUpdateProperties}
          title={t.translations.LATTICE_PROPERTIES_TITLE}
          emptyMessage={t.translations.LATTICE_NO_PROPERTIES}
        />
      ) : null}
    </div>
  );
}

function EdgeCard({
  edge,
  originRecord,
  destinationRecord,
  isApproved,
  isRejected,
  onToggle,
  locked,
  editingEnabled,
  onUpdateProperties,
}: {
  edge: StagedEdgeDTO;
  originRecord?: StagedRecordDTO;
  destinationRecord?: StagedRecordDTO;
  isApproved: boolean;
  isRejected: boolean;
  onToggle: (action: "approve" | "reject") => void;
  locked: boolean;
  editingEnabled: boolean;
  onUpdateProperties: (next: Record<string, unknown>) => Promise<void>;
}) {
  const { t } = useLanguage();
  const [expanded, setExpanded] = useState(false);
  const canEdit = editingEnabled && !locked;

  const formatRecord = (record: StagedRecordDTO | undefined, fallbackName: string | null) => {
    const recordName = record?.name ?? fallbackName ?? "?";
    const className = record?.class_name ?? "?";
    const classId = record?.extraction_class_id ?? "?";

    return `${recordName} (${className}: ${classId})`;
  };

  return (
    <div className="rounded-2xl border border-base-300 bg-base-200/50 p-4">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <p className="font-semibold break-words">
              {formatRecord(originRecord, edge.origin_record_name)} → {edge.relationship_name ?? "?"} →{" "}
              {formatRecord(destinationRecord, edge.destination_record_name)}
            </p>

            <span className="badge badge-outline">{t.translations.ID_LABEL}{edge.id}</span>

            <ValidationBadge itemType="edge" status={edge.validation_status} />
          </div>

          <ValidationExplanation itemType="edge" status={edge.validation_status} />

          <div className="mt-2 flex flex-wrap gap-2 text-xs text-base-content/60">
            <div
              className="tooltip flex items-center"
              data-tip={t.translations.LATTICE_HELP_SCORE_DESC}
            >
              <span className="rounded-full bg-base-200 px-3 py-1">
                {t.translations.LATTICE_SCORE}: {(edge.ensemble_score * 100).toFixed(0)}%
              </span>
            </div>

            <div className="tooltip flex items-center" data-tip={t.translations.LATTICE_HELP_FREQUENCY_DESC}>
              <span className="rounded-full bg-base-200 px-3 py-1">
                {t.translations.LATTICE_FREQUENCY}: {edge.frequency}
              </span>
            </div>
          </div>
        </div>

        <div className="flex items-start gap-1 sm:ml-4 shrink-0">
          <div className="flex justify-end">
            {edge.promoted_id ? (
              <span className="badge badge-success badge-outline">
                {t.translations.LATTICE_APPROVED}
              </span>
            ) : edge.rejected ? (
              <span className="badge badge-error badge-outline">
                {t.translations.LATTICE_REJECTED}
              </span>
            ) : (
              <DecisionButtons
                isApproved={isApproved}
                isRejected={isRejected}
                onToggle={onToggle}
              />
            )}
          </div>
          <ExpandToggle expanded={expanded} onToggle={() => setExpanded((prev) => !prev)} />
        </div>
      </div>

      {expanded ? (
        <AttributesPanel
          rawAttributes={edge.properties}
          canEdit={canEdit}
          onSave={onUpdateProperties}
          title={t.translations.LATTICE_PROPERTIES_TITLE}
          emptyMessage={t.translations.LATTICE_NO_PROPERTIES}
        />
      ) : null}
    </div>
  );
}

function RelationshipCard({
  rel,
  isApproved,
  isRejected,
  onToggle,
  locked,
  editingEnabled,
  onRename,
  onUpdateProperties,
}: {
  rel: StagedRelationshipDTO;
  isApproved: boolean;
  isRejected: boolean;
  onToggle: (action: "approve" | "reject") => void;
  locked: boolean;
  editingEnabled: boolean;
  onRename: (newName: string, confirmMerge: boolean) => Promise<void>;
  onUpdateProperties: (next: Record<string, unknown>) => Promise<void>;
}) {
  const { t } = useLanguage();
  const [expanded, setExpanded] = useState(false);
  const canEdit = editingEnabled && !locked;

  return (
    <div className="rounded-2xl border border-base-300 bg-base-200/50 p-4">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <p className="font-semibold break-words">
              <EditableName value={rel.name} canEdit={canEdit} onRename={onRename} t={t.translations} />
            </p>

            <span className="badge badge-outline">{t.translations.ID_LABEL}{rel.id}</span>

            <ValidationBadge itemType="relationship" status={rel.validation_status} />
          </div>

          <ValidationExplanation itemType="relationship" status={rel.validation_status} />

          {rel.ontology_relationship_id && (
            <p className="mt-2 text-xs text-base-content/60">
              Existing relationship ID: {rel.ontology_relationship_id}
            </p>
          )}

          {(rel.origin_class_name || rel.destination_class_name) && (
            <div className="mt-3 flex items-center gap-2 text-xs">
              <div>
                <p className="text-base-content/40 uppercase tracking-wide" style={{ fontSize: "0.625rem" }}>
                  {t.translations.LATTICE_ORIGIN}
                </p>
                <p className="mt-0.5 font-medium text-base-content/70">
                  {rel.origin_class_name ?? "?"}
                </p>
              </div>

              <span className="mt-3 text-base-content/30">→</span>

              <div>
                <p className="text-base-content/40 uppercase tracking-wide" style={{ fontSize: "0.625rem" }}>
                  {t.translations.LATTICE_DESTINATION}
                </p>
                <p className="mt-0.5 font-medium text-base-content/70">
                  {rel.destination_class_name ?? "?"}
                </p>
              </div>
            </div>
          )}
        </div>

        <div className="flex items-start gap-1 sm:ml-4 shrink-0">
          <div className="flex justify-end">
            {rel.ontology_relationship_id ? (
              <span className="badge badge-info badge-outline">
                {t.translations.LATTICE_ALREADY_IN_PROJECT}
              </span>
            ) : rel.promoted_id ? (
              <span className="badge badge-success badge-outline">
                {t.translations.LATTICE_APPROVED}
              </span>
            ) : rel.rejected ? (
              <span className="badge badge-error badge-outline">
                {t.translations.LATTICE_REJECTED}
              </span>
            ) : (
              <DecisionButtons
                isApproved={isApproved}
                isRejected={isRejected}
                onToggle={onToggle}
              />
            )}
          </div>
          <ExpandToggle expanded={expanded} onToggle={() => setExpanded((prev) => !prev)} />
        </div>
      </div>

      {expanded ? (
        <AttributesPanel
          rawAttributes={rel.properties}
          canEdit={canEdit}
          onSave={onUpdateProperties}
          title={t.translations.LATTICE_PROPERTIES_TITLE}
          emptyMessage={t.translations.LATTICE_NO_PROPERTIES}
        />
      ) : null}
    </div>
  );
}

function ExtractionDetailPanel({
  extractionId,
  extractionName,
  organizationId,
  projectId,
  onStatusChange,
  onExtractionChange,
}: {
  extractionId: number;
  extractionName: string;
  organizationId: number;
  projectId: number;
  onStatusChange?: () => void;
  onExtractionChange?: (newExtractionId: number) => void;
}) {
  const [staging, setStaging] = useState<ExtractionStagingResponseDTO | null>(
    null,
  );
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [isPromoting, setIsPromoting] = useState(false);
  const [activeTab, setActiveTab] = useState<DetailTab>("records");
  const [currentExtractionId, setCurrentExtractionId] = useState<number>(extractionId);
  const [recordsCount, setRecordsCount] = useState<number>(0);
  const [edgesCount, setEdgesCount] = useState<number>(0);
  const [classesCount, setClassesCount] = useState<number>(0);
  const [relationshipsCount, setRelationshipsCount] = useState<number>(0);



  const { t } = useLanguage();

  type ItemType = "records" | "classes" | "edges" | "relationships";

  const [approved, setApproved] = useState<Record<ItemType, Set<number>>>({
    records: new Set(), classes: new Set(), edges: new Set(), relationships: new Set(),
  });
  const [rejected, setRejected] = useState<Record<ItemType, Set<number>>>({
    records: new Set(), classes: new Set(), edges: new Set(), relationships: new Set(),
  });

  const toggleApproveByStatus = (status: string) => {
    const statuses = status === "valid_novel_invalid" ? ["valid", "novel_discovery", "invalid_schema"] : [status];

    const recordIds = visibleRecords
      .filter((r) => statuses.includes(r.validation_status as string))
      .map((r) => r.id);
    const classIds = visibleClasses
      .filter((c) => !c.ontology_class_id && statuses.includes(c.validation_status as string))
      .map((c) => c.id);
    const edgeIds = visibleEdges
      .filter((e) => statuses.includes(e.validation_status as string))
      .map((e) => e.id);
    const relationshipIds = visibleRelationships
      .filter((rel) => !rel.ontology_relationship_id && statuses.includes(rel.validation_status as string))
      .map((rel) => rel.id);

    const allApproved =
      recordIds.every((id) => approved.records.has(id)) &&
      classIds.every((id) => approved.classes.has(id)) &&
      edgeIds.every((id) => approved.edges.has(id)) &&
      relationshipIds.every((id) => approved.relationships.has(id));

    if (allApproved) {
      setApproved((prev) => ({
        records: new Set([...prev.records].filter((id) => !recordIds.includes(id))),
        classes: new Set([...prev.classes].filter((id) => !classIds.includes(id))),
        edges: new Set([...prev.edges].filter((id) => !edgeIds.includes(id))),
        relationships: new Set([...prev.relationships].filter((id) => !relationshipIds.includes(id))),
      }));

    } else {
      setApproved((prev) => ({
        records: new Set([...prev.records, ...recordIds]),
        classes: new Set([...prev.classes, ...classIds]),
        edges: new Set([...prev.edges, ...edgeIds]),
        relationships: new Set([...prev.relationships, ...relationshipIds]),
      }));

      setRejected((prev) => ({
        records: new Set([...prev.records].filter((id) => !recordIds.includes(id))),
        classes: new Set([...prev.classes].filter((id) => !classIds.includes(id))),
        edges: new Set([...prev.edges].filter((id) => !edgeIds.includes(id))),
        relationships: new Set([...prev.relationships].filter((id) => !relationshipIds.includes(id))),
      }));
    }
  };

  const isAllApproved = (status: string): boolean => {
    const statuses = status === "valid_novel_invalid" ? ["valid", "novel_discovery", "invalid_schema"] : [status];

    const recordIds = visibleRecords
      .filter((r) => statuses.includes(r.validation_status as string))
      .map((r) => r.id);
    const classIds = visibleClasses
      .filter((c) => !c.ontology_class_id && statuses.includes(c.validation_status as string))
      .map((c) => c.id);
    const edgeIds = visibleEdges
      .filter((e) => statuses.includes(e.validation_status as string))
      .map((e) => e.id);
    const relationshipIds = visibleRelationships
      .filter((rel) => !rel.ontology_relationship_id && statuses.includes(rel.validation_status as string))
      .map((rel) => rel.id);

    const nonEmptyCategories = [recordIds, classIds, edgeIds, relationshipIds].filter(
      (arr) => arr.length > 0,
    ).length;

    if (nonEmptyCategories === 0) {
      return false;
    }

    const allRecordsApproved =
      recordIds.length === 0 || recordIds.every((id) => approved.records.has(id));
    const allClassesApproved =
      classIds.length === 0 || classIds.every((id) => approved.classes.has(id));
    const allEdgesApproved =
      edgeIds.length === 0 || edgeIds.every((id) => approved.edges.has(id));
    const allRelationshipsApproved =
      relationshipIds.length === 0 ||
      relationshipIds.every((id) => approved.relationships.has(id));

    return (
      allRecordsApproved &&
      allClassesApproved &&
      allEdgesApproved &&
      allRelationshipsApproved
    );
  };

  const requestIdRef = useRef(0);

  useEffect(() => {
    setCurrentExtractionId(extractionId);
  }, [extractionId]);

  const fetchStaging = useCallback(async () => {
    const myRequestId = ++requestIdRef.current;

    try {
      const data = await getExtractionStaging(
        organizationId,
        projectId,
        currentExtractionId,
      );

      if (requestIdRef.current !== myRequestId) return;

      if (data.properties) {
        try {
          const props = JSON.parse(data.properties);
          const progress = props.progress || {};

          if (progress.records?.count) {
            setRecordsCount(progress.records?.count);
          }
          if (progress.classes?.count) {
            setClassesCount(progress.classes?.count);
          }
          if (progress.relationships?.count) {
            setRelationshipsCount(progress.relationships?.count);
          }
          if (progress.edges?.count) {
            setEdgesCount(progress.edges?.count);
          }
        } catch (parseError) {
          console.warn("Failed to parse properties.progress JSON", parseError);
        }
      }

      setStaging(data);

      if (data.records.length > 0) {
        setRecordsCount(data.records.length);
      }
      if (data.classes.length > 0) {
        setClassesCount(data.classes.length);
      }
      if (data.edges.length > 0) {
        setEdgesCount(data.edges.length);
      }
      if (data.relationships.length > 0) {
        setRelationshipsCount(data.relationships.length);
      }

      if (NOT_RUNNING_STATUSES.includes(data.status)) {
        onStatusChange?.();
      }
      setApproved((prev) => ({
        records: new Set([...prev.records].filter((id) =>
          data.records.some((r) => r.id === id && !r.promoted_id && !r.rejected),
        )),
        classes: new Set([...prev.classes].filter((id) =>
          data.classes.some((c) => c.id === id && !c.promoted_id && !c.rejected && !c.ontology_class_id),
        )),
        edges: new Set([...prev.edges].filter((id) =>
          data.edges.some((e) => e.id === id && !e.promoted_id && !e.rejected),
        )),
        relationships: new Set([...prev.relationships].filter((id) =>
          data.relationships.some((r) => r.id === id && !r.promoted_id && !r.rejected && !r.ontology_relationship_id),
        )),
      }));

      setRejected((prev) => ({
        records: new Set([...prev.records].filter((id) =>
          data.records.some((r) => r.id === id && !r.promoted_id && !r.rejected),
        )),
        classes: new Set([...prev.classes].filter((id) =>
          data.classes.some((c) => c.id === id && !c.promoted_id && !c.rejected && !c.ontology_class_id),
        )),
        edges: new Set([...prev.edges].filter((id) =>
          data.edges.some((e) => e.id === id && !e.promoted_id && !e.rejected),
        )),
        relationships: new Set([...prev.relationships].filter((id) =>
          data.relationships.some((r) => r.id === id && !r.promoted_id && !r.rejected && !r.ontology_relationship_id),
        )),
      }));
      setError(null);
    } catch {
      if (requestIdRef.current !== myRequestId) return;
      setError(t.translations.LATTICE_FAILED_LOAD_EXTRACTION);
    } finally {
      if (requestIdRef.current === myRequestId) setIsLoading(false);
    }
  }, [
    organizationId,
    projectId,
    currentExtractionId,
    onStatusChange,
    t.translations.LATTICE_FAILED_LOAD_EXTRACTION,
  ]);

  const toggleItem = (type: ItemType, id: number, action: "approve" | "reject") => {
    const setter = action === "approve" ? setApproved : setRejected;
    const otherSetter = action === "approve" ? setRejected : setApproved;
    setter((prev) => {
      const next = new Set(prev[type]);
      next.has(id) ? next.delete(id) : next.add(id);
      return { ...prev, [type]: next };
    });
    // Uncheck the opposite column if checking this one
    otherSetter((prev) => {
      const next = new Set(prev[type]);
      next.delete(id);
      return { ...prev, [type]: next };
    });
  };

  useEffect(() => {
    setIsLoading(true);
    setStaging(null);
    setError(null);
    setActiveTab("records");
    setApproved({ records: new Set(), classes: new Set(), edges: new Set(), relationships: new Set() });
    setRejected({ records: new Set(), classes: new Set(), edges: new Set(), relationships: new Set() });
    void fetchStaging();
  }, [fetchStaging]);

  useEffect(() => {
    if (!staging || NOT_RUNNING_STATUSES.includes(staging.status)) {
      return;
    }

    let cancelled = false;

    const poll = async () => {
      await fetchStaging();

      if (!cancelled) {
        timeoutId = window.setTimeout(poll, 3000);
      }
    };

    let timeoutId = window.setTimeout(poll, 3000);

    return () => {
      cancelled = true;
      window.clearTimeout(timeoutId);
    };
  }, [staging?.status, fetchStaging, currentExtractionId]);

  const handleTriggerLatticeExtraction = useCallback(async (staging: ExtractionStagingResponseDTO) => {
    try {
      const extraction = await getExtractionStaging(organizationId, projectId, staging.id);

      const record = await getRecord(organizationId, projectId, extraction.record_id as number, true);

      let confidenceThreshold: number | undefined;
      try {
        const parsed = staging.properties ? JSON.parse(staging.properties) : null;
        if (typeof parsed?.confidence_threshold === "number") {
          confidenceThreshold = parsed.confidence_threshold;
        }
      } catch {
      }

      const newExtractionId = await triggerLatticeExtraction(
        organizationId as number,
        projectId,
        extraction.record_id as number,
        {
          data_source_id: record.dataSourceId as number,
          mode: staging!.mode as TriggerLatticeExtractionMode,
          confidence_threshold: confidenceThreshold,
        },
      );

      if (newExtractionId) {
        if (projectId) localStorage.setItem(storageKey(projectId), String(newExtractionId));
        setCurrentExtractionId(Number(newExtractionId));
        onExtractionChange?.(currentExtractionId);
        const newExtraction = await getExtractionStaging(organizationId, projectId, Number(newExtractionId));
        setStaging(newExtraction);
      } else {
        if (projectId) localStorage.setItem(storageKey(projectId), String(staging.id));
        onExtractionChange?.(staging.id);
        setStaging(staging);
      }

      onStatusChange?.();
    } catch (error: any) {
      if (error?.response?.status === 400) {
        toast(t.translations.LATTICE_EMBEDDINGS_GENERATING, { icon: "⏳" });
      } else {
        console.error("Error triggering Lattice extraction:", error);
        toast.error(t.translations.LATTICE_FAILED_TO_START_ANALYSIS);
      }
    }
  }, [
    organizationId,
    projectId,
    onStatusChange,
    t.translations,
  ]);

  useEffect(() => {
    if (staging?.status === "failed") {
      const timeoutId = window.setTimeout(() => {
        fetchStaging();
      }, 3000);

      return () => {
        window.clearTimeout(timeoutId);
      };
    }
  }, [staging?.status, fetchStaging]);

  // --- Staged item editing: rename + full-replace properties -------------------------------------
  // These intentionally do NOT catch errors themselves (aside from properties edits, which have no
  // conflict flow) — EditableName needs the raw rejection to tell a 409 merge-conflict apart from any
  // other failure, so it does its own try/catch around the call.

  const handleRenameClass = useCallback(async (classId: number, newName: string, confirmMerge: boolean) => {
    await renameExtractionClass(organizationId, projectId, currentExtractionId, classId, {
      new_name: newName,
      confirm_merge: confirmMerge,
    });
    await fetchStaging();
  }, [organizationId, projectId, currentExtractionId, fetchStaging]);

  const handleRenameRelationship = useCallback(async (relationshipId: number, newName: string, confirmMerge: boolean) => {
    await renameExtractionRelationship(organizationId, projectId, currentExtractionId, relationshipId, {
      new_name: newName,
      confirm_merge: confirmMerge,
    });
    await fetchStaging();
  }, [organizationId, projectId, currentExtractionId, fetchStaging]);

  const handleRenameRecord = useCallback(async (recordId: number, newName: string) => {
    await renameExtractionRecord(organizationId, projectId, currentExtractionId, recordId, {
      new_name: newName,
      confirm_merge: false,
    });
    await fetchStaging();
  }, [organizationId, projectId, currentExtractionId, fetchStaging]);

  const handleUpdateClassProperties = useCallback(async (classId: number, next: Record<string, unknown>) => {
    try {
      await updateExtractionClassProperties(organizationId, projectId, currentExtractionId, classId, {
        properties: JSON.stringify(next),
      });
      await fetchStaging();
      toast.success(t.translations.LATTICE_PROPERTIES_SAVED_TOAST);
    } catch (error) {
      toast.error(extractApiErrorMessage(error, t.translations.LATTICE_PROPERTIES_UPDATE_FAILED));
      await fetchStaging();
    }
  }, [organizationId, projectId, currentExtractionId, fetchStaging, t.translations]);

  const handleUpdateRelationshipProperties = useCallback(async (relationshipId: number, next: Record<string, unknown>) => {
    try {
      await updateExtractionRelationshipProperties(organizationId, projectId, currentExtractionId, relationshipId, {
        properties: JSON.stringify(next),
      });
      await fetchStaging();
      toast.success(t.translations.LATTICE_PROPERTIES_SAVED_TOAST);
    } catch (error) {
      toast.error(extractApiErrorMessage(error, t.translations.LATTICE_PROPERTIES_UPDATE_FAILED));
      await fetchStaging();
    }
  }, [organizationId, projectId, currentExtractionId, fetchStaging, t.translations]);

  const handleUpdateRecordProperties = useCallback(async (recordId: number, next: Record<string, unknown>) => {
    try {
      await updateExtractionRecordProperties(organizationId, projectId, currentExtractionId, recordId, {
        properties: JSON.stringify(next),
      });
      await fetchStaging();
      toast.success(t.translations.LATTICE_PROPERTIES_SAVED_TOAST);
    } catch (error) {
      toast.error(extractApiErrorMessage(error, t.translations.LATTICE_PROPERTIES_UPDATE_FAILED));
      await fetchStaging();
    }
  }, [organizationId, projectId, currentExtractionId, fetchStaging, t.translations]);

  const handleRemoveRecordLabel = useCallback(async (recordId: number, labelId: number) => {
    const record = staging?.records.find((r) => r.id === recordId);
    const remainingLabelIds = (record?.labels ?? [])
      .filter((label) => label.id !== labelId)
      .map((label) => label.id);

    try {
      await updateExtractionRecordLabels(organizationId, projectId, currentExtractionId, recordId, {
        label_ids: remainingLabelIds,
      });
      await fetchStaging();
      toast.success(t.translations.LATTICE_LABEL_REMOVED_TOAST);
    } catch (error) {
      toast.error(extractApiErrorMessage(error, t.translations.LATTICE_LABEL_UPDATE_FAILED));
      await fetchStaging();
    }
  }, [staging, organizationId, projectId, currentExtractionId, fetchStaging, t.translations]);

  const handleUpdateEdgeProperties = useCallback(async (edgeId: number, next: Record<string, unknown>) => {
    try {
      await updateExtractionEdgeProperties(organizationId, projectId, currentExtractionId, edgeId, {
        properties: JSON.stringify(next),
      });
      await fetchStaging();
      toast.success(t.translations.LATTICE_PROPERTIES_SAVED_TOAST);
    } catch (error) {
      toast.error(extractApiErrorMessage(error, t.translations.LATTICE_PROPERTIES_UPDATE_FAILED));
      await fetchStaging();
    }
  }, [organizationId, projectId, currentExtractionId, fetchStaging, t.translations]);

  const handleSave = async () => {
    if (!staging) return;
    try {
      setIsPromoting(true);

      const filterApproved = <T extends { id: number; rejected?: boolean; promoted_id: number | null }>(
        items: T[],
        approvedSet: Set<number>,
      ) => {
        return [...approvedSet].filter((id) => {
          const item = items.find((i) => i.id === id);
          return item && !item.rejected && !item.promoted_id;
        });
      };

      const filterRejected = <T extends { id: number; rejected?: boolean; promoted_id: number | null }>(
        items: T[],
        rejectedSet: Set<number>,
      ) => {
        return [...rejectedSet].filter((id) => {
          const item = items.find((i) => i.id === id);
          return item && !item.promoted_id && !item.rejected;
        });
      };

      const filteredApproved = {
        record_ids: filterApproved(staging.records, approved.records),
        class_ids: filterApproved(staging.classes, approved.classes),
        edge_ids: filterApproved(staging.edges, approved.edges),
        relationship_ids: filterApproved(staging.relationships, approved.relationships),
      };

      const filteredRejected = {
        record_ids: filterRejected(staging.records, rejected.records),
        class_ids: filterRejected(staging.classes, rejected.classes),
        edge_ids: filterRejected(staging.edges, rejected.edges),
        relationship_ids: filterRejected(staging.relationships, rejected.relationships),
      };

      const hasApprovals = Object.values(filteredApproved).some(arr => arr.length > 0);
      const hasRejections = Object.values(filteredRejected).some(arr => arr.length > 0);

      if (hasApprovals) {
        await promoteExtraction(organizationId, projectId, extractionId, filteredApproved);
        await fetchStaging();
      }
      if (hasRejections) {
        await rejectExtraction(organizationId, projectId, extractionId, {
          ...filteredRejected,
          reject_by_status: [],
          reject_all_remaining: false,
        });
        await fetchStaging();
      }

      toast.success(t.translations.LATTICE_EXTRACTION_APPROVED_TOAST);

      await fetchStaging();
      onStatusChange?.();

      setApproved({ records: new Set(), classes: new Set(), edges: new Set(), relationships: new Set() });
      setRejected({ records: new Set(), classes: new Set(), edges: new Set(), relationships: new Set() });
    } catch (error: any) {
      toast.error(extractApiErrorMessage(error, t.translations.LATTICE_PROCESS_FAILED));
    } finally {
      setIsPromoting(false);
    }
  };

  if (isLoading) {
    return (
      <div className="flex h-64 items-center justify-center">
        <span className="loading loading-spinner loading-lg" />
      </div>
    );
  }

  if (error || !staging) {
    return (
      <div className="p-4">
        <p className="text-error">
          {error ?? t.translations.LATTICE_NO_EXTRACTION_DATA}
        </p>
      </div>
    );
  }

  const isRunning = !NOT_RUNNING_STATUSES.includes(staging.status);
  const canDecide =
    staging.status === "complete" ||
    staging.status === "partially_promoted";
  // Rename/property edits share the same backend gate as promote/reject (LoadExtractionForEditing
  // requires "complete" or "partially_promoted"), and should also pause while a bulk save is in flight.
  const editingEnabled = canDecide && !isPromoting;
  const tabs: DetailTab[] = ["classes", "relationships", "records", "edges"];

  const tabLabels: Record<DetailTab, string> = {
    records: t.translations.RECORDS,
    classes: t.translations.CLASSES,
    edges: t.translations.LATTICE_EDGES,
    relationships: t.translations.RELATIONSHIPS,
  };

  const visibleRecords = staging.records;
  const visibleClasses = staging.classes;
  const visibleEdges = staging.edges;
  const visibleRelationships = staging.relationships;

  const countByStatus = (status: string) =>
    visibleRecords.filter((r) => r.validation_status === status).length +
    visibleClasses.filter(
      (c) => !c.ontology_class_id && c.validation_status === status,
    ).length +
    visibleEdges.filter((e) => e.validation_status === status).length +
    visibleRelationships.filter(
      (r) => !r.ontology_relationship_id && r.validation_status === status,
    ).length;

  const validCount = countByStatus("valid");
  const novelDiscoveryCount = countByStatus("novel_discovery");
  const invalidSchemaCount = countByStatus("invalid_schema");

  const hasPendingDecisions = (
    ["records", "classes", "edges", "relationships"] as ItemType[]
  ).some((type) => approved[type].size > 0 || rejected[type].size > 0);

  return (
    <div className="flex flex-col gap-4">
      {/* Header: title + status + approve/reject */}
      <div className="flex flex-col gap-2">
        <h2 className="text-lg font-bold">
          {t.translations.LATTICE_EXTRACTION_NUMBER}
          {staging.id}
          {extractionName ? ` -  ${extractionName}` : ""}
        </h2>

        {/* Row 1: status + mode on left, buttons on right */}
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex flex-wrap items-center gap-2">
            <span
              className={`badge ${extractionStatusBadgeClass(staging.status)}`}
            >
              {isRunning ? (
                <>
                  <span className="loading loading-spinner loading-xs mr-1" />
                  {statusLabel(staging.status, t.translations)}
                </>
              ) : (
                statusLabel(staging.status, t.translations)
              )}
            </span>
            {staging.mode && (
              <span className="text-sm font-medium text-base-content/50 capitalize">
                {staging.mode}
              </span>
            )}
          </div>
        </div>

        {/* Row 2: description on left, note on right */}
        <div className="flex flex-wrap items-start justify-between gap-2">
          <p className="text-sm text-base-content/70">
            {isRunning ? (
              <span>{t.translations.LATTICE_EXTRACTION_RUNNING}</span>
            ) : canDecide ? (
              <span>{t.translations.LATTICE_EXTRACTION_REVIEW}</span>
            ) : staging.status === "failed" ? (
              <>
                <p className="text-sm text-red-600 font-bold">
                  {t.translations.LATTICE_EXTRACTION_FAILED_MSG}
                </p>
                <div className="mt-4 p-3 bg-red-100 text-red-600 rounded-lg">
                  <p className="font-bold">{t.translations.ERROR_DETAILS}</p>
                  <p>{staging.failure_message}</p>
                </div>
                {/* Retry Extraction Button */}
                {staging.record_id && (
                  <button
                    className="btn btn-error btn-sm mt-4"
                    onClick={() => handleTriggerLatticeExtraction(staging)}
                  >
                    {t.translations.RETRY} {t.translations.LATTICE_EXTRACTION_NUMBER}{staging.id}
                  </button>
                )}
              </>
            ) : staging.status === "rejected" ? (
              <span>{t.translations.LATTICE_EXTRACTION_REJECTED_MSG}</span>
            ) : (
              <>
                <span>{t.translations.LATTICE_EXTRACTION_BEEN}</span>{" "}
                <span>{statusLabel(staging.status, t.translations)}.</span>
                <ArrowTopRightOnSquareIcon className="size-4" />
              </>
            )}
          </p>
          <div>
          </div>
          {canDecide && (
            <div className="flex flex-wrap gap-2">
              <button
                type="button"
                className={`btn btn-outline btn-success btn-sm ${isAllApproved("valid") ? "bg-green-500 text-white border-green-600" : ""}`}
                onClick={() => toggleApproveByStatus("valid")}
                disabled={isPromoting || validCount === 0}
              >
                <CheckCircleIcon className="size-4" />
                {t.translations.OAUTH_DEVICE_APPROVE} {t.translations.VALID_LABEL} ({validCount})
              </button>

              <button
                type="button"
                className={`btn btn-outline btn-warning btn-sm ${isAllApproved("novel_discovery") ? "bg-yellow-400 text-white border-yellow-500" : ""}`}
                onClick={() => toggleApproveByStatus("novel_discovery")}
                disabled={isPromoting || novelDiscoveryCount === 0}
              >
                <CheckCircleIcon className="size-4" />
                {t.translations.OAUTH_DEVICE_APPROVE} {t.translations.LATTICE_NOVEL_DISCOVERY_LABEL} ({novelDiscoveryCount})
              </button>

              <button
                type="button"
                className={`btn btn-outline btn-sm border-[oklch(68%_0.13_224)] text-[oklch(68%_0.13_224)] hover:bg-[oklch(68%_0.13_224)] hover:border-[oklch(68%_0.13_224)] hover:text-black ${isAllApproved("invalid_schema") ? "bg-[oklch(68%_0.13_224)] text-black border-[oklch(68%_0.13_224)]" : ""}`}
                onClick={() => toggleApproveByStatus("invalid_schema")}
                disabled={isPromoting || invalidSchemaCount === 0}
              >
                <CheckCircleIcon className="size-4" />
                {t.translations.OAUTH_DEVICE_APPROVE} {t.translations.LATTICE_SUGGESTED_SCHEMA_ADDITIONS} ({invalidSchemaCount})
              </button>

              <button
                type="button"
                className={`btn btn-outline btn-primary btn-sm ${isAllApproved("valid_novel_invalid") ? "bg-blue-600 text-white border-blue-700" : ""}`}
                onClick={() => toggleApproveByStatus("valid_novel_invalid")}
                disabled={isPromoting || (validCount + novelDiscoveryCount + invalidSchemaCount === 0)}
              >
                <CheckCircleIcon className="size-4" />
                {t.translations.LATTICE_APPROVE_ALL} ({validCount + novelDiscoveryCount + invalidSchemaCount})
              </button>

              <button
                type="button"
                className="btn btn-primary btn-sm"
                onClick={handleSave}
                disabled={isPromoting || !hasPendingDecisions}
              >
                {isPromoting ? <span className="loading loading-spinner loading-xs" /> : null}
                {t.translations.SAVE}
              </button>
            </div>
          )}
        </div>
      </div>

      {/* Summary card */}
      <div className="rounded-2xl border border-base-300 bg-base-100 p-4 shadow-sm">
        <h3 className="mb-3 text-sm font-semibold text-base-content/70">
          {t.translations.LATTICE_SUMMARY}
        </h3>
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
          {(
            [
              { label: t.translations.RECORDS, count: recordsCount },
              { label: t.translations.CLASSES, count: classesCount },
              {
                label: t.translations.RELATIONSHIPS,
                count: relationshipsCount,
              },
              {
                label: t.translations.LATTICE_EDGES,
                count: edgesCount,
              },
            ] as const
          ).map(({ label, count }) => (
            <div
              key={label}
              className="rounded-xl border border-base-300 bg-base-200/50 px-4 py-3 text-center"
            >
              <p className="text-xs font-medium text-base-content/60">
                {label}
              </p>
              <p className="text-2xl font-bold">{count}</p>
            </div>
          ))}
        </div>
      </div>

      {/* Items card with tabs */}
      <div className="rounded-2xl border border-base-300 bg-base-100 p-4 shadow-sm">
        <div className="flex flex-wrap gap-2">
          {tabs.map((tab) => (
            <button
              key={tab}
              type="button"
              className={`btn btn-sm ${activeTab === tab ? "btn-primary" : "btn-ghost"}`}
              onClick={() => setActiveTab(tab)}
            >
              {tabLabels[tab]}
            </button>
          ))}
        </div>

        <div className="mt-4 space-y-3">
          {activeTab === "records" &&
            (visibleRecords.length === 0 ? (
              <EmptyState message={t.translations.LATTICE_NO_RECORDS_STAGED} />
            ) : (
              visibleRecords.map((record) => (
                <RecordCard
                  key={record.id}
                  record={record}
                  isApproved={approved.records.has(record.id)}
                  isRejected={rejected.records.has(record.id)}
                  locked={isRecordLocked(record)}
                  editingEnabled={editingEnabled}
                  onToggle={(action) => toggleItem("records", record.id, action)}
                  onRename={(newName) => handleRenameRecord(record.id, newName)}
                  onUpdateProperties={(next) => handleUpdateRecordProperties(record.id, next)}
                  onRemoveLabel={(labelId) => handleRemoveRecordLabel(record.id, labelId)}
                />
              ))
            ))}

          {activeTab === "classes" &&
            (visibleClasses.length === 0 ? (
              <EmptyState message={t.translations.LATTICE_NO_CLASSES_STAGED} />
            ) : (
              visibleClasses.map((cls) => (
                <ClassCard
                  key={cls.id}
                  cls={cls}
                  isApproved={approved.classes.has(cls.id)}
                  isRejected={rejected.classes.has(cls.id)}
                  locked={isClassLocked(cls)}
                  editingEnabled={editingEnabled}
                  onToggle={(action) => toggleItem("classes", cls.id, action)}
                  onRename={(newName, confirmMerge) => handleRenameClass(cls.id, newName, confirmMerge)}
                  onUpdateProperties={(next) => handleUpdateClassProperties(cls.id, next)}
                />
              ))
            ))}

          {activeTab === "edges" &&
            (visibleEdges.length === 0 ? (
              <EmptyState message={t.translations.LATTICE_NO_EDGES_STAGED} />
            ) : (
              visibleEdges.map((edge) => {
                const originRecord = visibleRecords.find((record) => record.id === edge.origin_record_id);
                const destinationRecord = visibleRecords.find((record) => record.id === edge.destination_record_id);
                return (
                  <EdgeCard
                    key={edge.id}
                    edge={edge}
                    originRecord={originRecord}
                    destinationRecord={destinationRecord}
                    isApproved={approved.edges.has(edge.id)}
                    isRejected={rejected.edges.has(edge.id)}
                    locked={isEdgeLocked(edge)}
                    editingEnabled={editingEnabled}
                    onToggle={(action) => toggleItem("edges", edge.id, action)}
                    onUpdateProperties={(next) => handleUpdateEdgeProperties(edge.id, next)}
                  />
                );
              })
            ))}

          {activeTab === "relationships" &&
            (visibleRelationships.length === 0 ? (
              <EmptyState
                message={t.translations.LATTICE_NO_RELATIONSHIPS_STAGED}
              />
            ) : (
              visibleRelationships.map((rel) => (
                <RelationshipCard
                  key={rel.id}
                  rel={rel}
                  isApproved={approved.relationships.has(rel.id)}
                  isRejected={rejected.relationships.has(rel.id)}
                  locked={isRelationshipLocked(rel)}
                  editingEnabled={editingEnabled}
                  onToggle={(action) => toggleItem("relationships", rel.id, action)}
                  onRename={(newName, confirmMerge) => handleRenameRelationship(rel.id, newName, confirmMerge)}
                  onUpdateProperties={(next) => handleUpdateRelationshipProperties(rel.id, next)}
                />
              ))
            ))}
        </div>
      </div>
    </div>
  );
}

function storageKey(projId: number) {
  return `lattice_selected_extraction_${projId}`;
}

export default function LatticeDecisionsPage() {
  const router = useRouter();
  const { t } = useLanguage();
  const { organization } = useOrganizationSession();
  const { project } = useProjectSession();

  const [selectedId, setSelectedId] = useState<number | null>(null);

  const [items, setItems] = useState<ExtractionListItemDTO[]>([]);
  const [isListLoading, setIsListLoading] = useState(true);
  const [listError, setListError] = useState<string | null>(null);
  const [names, setNames] = useState<Record<string, string>>({});

  const orgId = organization?.organizationId as number | undefined;
  const projId = project?.projectId as number | undefined;
  const insightHidden = isInsightHidden();

  const [showHelpText, setShowHelpText] = useState(false);
  const [showGuide, setShowGuide] = useState(false);

  const {
    currentPage: extractionPage,
    pageSize: extractionPageSize,
    paginatedItems: paginatedExtractions,
    resetPagination: resetExtractionPagination,
    setCurrentPage: setExtractionPage,
    setPageSize: setExtractionPageSize,
    totalPages: extractionTotalPages,
  } = useLocalPagination({
    items: items,
    initialPageSize: 5,
  });

  const refreshList = useCallback(() => {
    if (!orgId || !projId) return;
    listExtractions(orgId, projId)
      .then((response) => {
        if (response?.items) {
          setItems(response.items);

          const latestExtraction = response.items.reduce(
            (prev, current) => (current.id > prev.id ? current : prev),
            response.items[0],
          );

          if (latestExtraction) {
            if (!selectedId || !response.items.some((item) => item.id === selectedId)) {
              if (projId) localStorage.setItem(storageKey(projId), String(latestExtraction.id));

              const latestIndex = response.items.findIndex((item) => item.id === latestExtraction.id);
              if (latestIndex !== -1) {
                const pageSize = extractionPageSize;
                const pageNumber = Math.floor(latestIndex / pageSize) + 1;
                setExtractionPage(pageNumber);
              }

              setSelectedId(latestExtraction.id);
            }
          }
        } else {
          setItems([]);
        }
      })
      .catch(() =>
        setListError(t.translations.LATTICE_FAILED_LOAD_EXTRACTIONS),
      );
  }, [
    orgId,
    projId,
    selectedId,
    extractionPageSize,
    setExtractionPage,
    t.translations.LATTICE_FAILED_LOAD_EXTRACTIONS,
  ]);

  useEffect(() => {
    if (!selectedId || items.length === 0) return;

    const idx = items.findIndex((item) => item.id === selectedId);
    if (idx === -1) return;

    const pageSize = extractionPageSize;
    const pageNumber = Math.floor(idx / pageSize) + 1;
    setExtractionPage(pageNumber);
  }, [selectedId, items, extractionPageSize, setExtractionPage]);

  useEffect(() => {
    if (insightHidden) {
      router.replace("/");
    }
  }, [insightHidden, router]);

  useEffect(() => {
    if (insightHidden) return;
    if (!orgId || !projId) return;

    setIsListLoading(true);

    listExtractions(orgId, projId)
      .then((response) => {
        if (response?.items) {
          setItems(response.items);
        } else {
          setItems([]);
        }
      })
      .catch(() => {
        setListError(t.translations.LATTICE_FAILED_LOAD_EXTRACTIONS);
      })
      .finally(() => {
        setIsListLoading(false);
      });
  }, [
    insightHidden,
    orgId,
    projId,
    t.translations.LATTICE_FAILED_LOAD_EXTRACTIONS,
  ]);

  // Restore last selected extraction when arriving without a query param
  useEffect(() => {
    if (!selectedId && projId) {
      const saved = localStorage.getItem(storageKey(projId));
      if (saved) setSelectedId(Number(saved));
    }
  }, [projId, selectedId]);

  const handleSelect = (id: number) => {
    setSelectedId(id);
    if (projId) localStorage.setItem(storageKey(projId), String(id));
  };

  if (insightHidden) {
    return null;
  }

  useEffect(() => {
    resetExtractionPagination();
  }, [resetExtractionPagination]);

  useEffect(() => {
    let cancelled = false;
    async function loadNames() {
      const entries = await Promise.all(
        paginatedExtractions.map(async (item) => {
          let res = null;
          if (item.source_record_id == null) return null;
          res = await getRecord(Number(orgId), Number(projId), item.source_record_id);
          return [item.id, res.name] as const;
        }),
      );
      const validEntries = entries.filter(
        (entry): entry is readonly [number, string] => entry !== null,
      );
      if (!cancelled) {
        setNames(Object.fromEntries(validEntries));
      }
    }
    loadNames();
    return () => {
      cancelled = true;
    };
  }, [paginatedExtractions, orgId, projId]);

  return (
    <main className="min-h-screen bg-base-200/30">
      {/* Page header */}
      <section className="border-b border-base-300 bg-base-100">
        <div className="flex justify-end mr-10">
          <div className="btn" onClick={() => setShowGuide(true)}>{t.translations.ONTOLOGICAL_GUIDE}</div>
          <OntologicalGuide
            isOpen={showGuide}
            onClose={() => setShowGuide(false)}
            orgId={orgId}
            projectId={projId}
          />
        </div>
        <div className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-3 py-5 sm:px-6 lg:px-8">
          <div>
            <p className="text-xs font-semibold uppercase tracking-wide text-base-content/60">
              {t.translations.LATTICE_EXTRACTIONS_PANEL_TITLE}
            </p>
            <div className="flex flex-wrap items-center gap-3">
              <h1 className="text-2xl font-bold text-base-content sm:text-3xl">
                {t.translations.LATTICE_PAGE_TITLE}
              </h1>
              <BetaBadge size="sm" />
            </div>
            <p className="mt-3 max-w-4xl text-base-content/70">
              {t.translations.LATTICE_PAGE_DESCRIPTION_INTRO}{" "}
              <span className="font-medium">
                {t.translations.LATTICE_VALID_LABEL}
              </span>{" "}
              {t.translations.LATTICE_VALID_DESCRIPTION}{" "}
              <span className="font-medium">
                {t.translations.LATTICE_NOVEL_DISCOVERY_LABEL}
              </span>{" "}
              {t.translations.LATTICE_NOVEL_DISCOVERY_DESCRIPTION}{" "}
              <span className="font-medium">
                {t.translations.LATTICE_SUGGESTED_SCHEMA_ADDITION_LABEL}
              </span>{" "}
              {t.translations.LATTICE_SUGGESTED_SCHEMA_ADDITION_DESCRIPTION}{" "}
              {t.translations.LATTICE_APPROVE_PROMOTES_ALL}
            </p>
          </div>
          <div
            className="flex cursor-pointer items-center gap-1"
            onClick={() => setShowHelpText((v) => !v)}
          >
            {t.translations.LATTICE_ADDITIONAL_INFO}
            {showHelpText ? (
              <ChevronUpIcon className="size-5 shrink-0" />
            ) : (
              <ChevronDownIcon className="size-5 shrink-0" />
            )}
          </div>
          {showHelpText && (
            <div>
              <h3 className="font-bold">{t.translations.LATTICE_HELP_APPROVE_REJECT_TITLE}</h3>
              <p className="text-sm text-base-content/70">
                {t.translations.LATTICE_HELP_APPROVE_DESC}
                <br />
                {t.translations.LATTICE_HELP_REJECT_DESC}
                <br />
                <br />
                {t.translations.LATTICE_HELP_DEPENDENCIES_DESC}
              </p>
              <br />
              <h3 className="font-bold">{t.translations.LATTICE_HELP_ITEM_TYPES_TITLE}</h3>
              <p className="text-sm text-base-content/70">
                {t.translations.LATTICE_HELP_ITEM_TYPES_DESC}
              </p>
              <ul className="ml-10 list-disc text-sm text-base-content/70">
                <li>
                  <span className="badge badge-success">{t.translations.VALID_LABEL}</span> - {t.translations.LATTICE_HELP_TYPE_VALID_DESC}
                </li>
                <li>
                  <span className="badge badge-warning">{t.translations.LATTICE_NOVEL_DISCOVERY_LABEL}</span> - {t.translations.LATTICE_HELP_TYPE_NOVEL_DISCOVERY_DESC}
                </li>
                <li>
                  <span className="badge bg-[oklch(68%_0.13_224)] text-white border-[oklch(68%_0.13_224)]">{t.translations.LATTICE_HELP_TYPE_SCHEMA_ADDITION}</span> - {t.translations.LATTICE_HELP_TYPE_SCHEMA_ADDITION_DESC}
                </li>
              </ul>
              <br />
              <h3 className="font-bold">Score</h3>
              <p className="text-sm text-base-content/70">
                {t.translations.LATTICE_HELP_SCORE_DESC}
              </p>
              <br />
              <h3 className="font-bold">Frequency</h3>
              <p className="text-sm text-base-content/70">
                {t.translations.LATTICE_HELP_FREQUENCY_DESC}
              </p>
              <br />
            </div>
          )}
        </div>
      </section>

      <section className="mx-auto w-full max-w-7xl px-3 py-5 sm:px-6 lg:px-8">
        <div className="grid gap-6 lg:grid-cols-[410px_1fr]">
          {/* Left: extraction list */}
          <aside className="rounded-2xl border border-base-300 bg-base-100 shadow-sm overflow-hidden self-start">
            <div className="border-b border-base-300 px-4 py-3">
              <h2 className="text-sm font-semibold text-base-content/70">
                {t.translations.LATTICE_EXTRACTIONS_PANEL_TITLE}
              </h2>
            </div>

            {isListLoading ? (
              <div className="flex h-32 items-center justify-center">
                <span className="loading loading-spinner loading-md" />
              </div>
            ) : listError ? (
              <p className="p-4 text-sm text-error">{listError}</p>
            ) : items.length === 0 ? (
              <p className="p-4 text-sm text-base-content/60">
                {t.translations.LATTICE_NO_EXTRACTIONS}
              </p>
            ) : (
              <ul className="divide-y divide-base-200 max-h-[60vh] overflow-y-auto">
                {paginatedExtractions.map((item) => (
                  <li key={item.id}>
                    <button
                      type="button"
                      className={`flex w-full items-center justify-between gap-3 px-4 py-3 text-left transition hover:bg-base-200/60 ${selectedId === item.id
                        ? "bg-base-200/80 font-semibold"
                        : ""
                        }`}
                      onClick={() => handleSelect(item.id)}
                    >
                      <div className="min-w-0">
                        <p className="truncate text-sm">
                          {t.translations.LATTICE_EXTRACTION_NUMBER}
                          {item.id}
                        </p>
                        <p className="truncate text-sm">{names[item.id] ? names[item.id] : ""}</p>
                        <div className="mt-2 grid grid-cols-2 gap-x-2">
                          <div>
                            <p
                              className="text-base-content/40 uppercase tracking-wide"
                              style={{ fontSize: "0.625rem" }}
                            >
                              {t.translations.LATTICE_STATUS_HEADER}
                            </p>
                            <div className="mt-0.5 flex h-4 items-center">
                              <span
                                className={`badge badge-xs ${extractionStatusBadgeClass(item.status)}`}
                              >
                                {statusLabel(item.status, t.translations)}
                              </span>
                            </div>
                          </div>
                          {item.mode && (
                            <div>
                              <p
                                className="text-base-content/40 uppercase tracking-wide"
                                style={{ fontSize: "0.625rem" }}
                              >
                                {t.translations.LATTICE_MODE_HEADER}
                              </p>
                              <div className="mt-0.5 flex h-4 items-center">
                                <p className="text-xs font-medium text-base-content/70 capitalize">
                                  {item.mode}
                                </p>
                              </div>
                            </div>
                          )}
                        </div>
                      </div>
                      <ArrowRightIcon
                        className={`size-4 flex-shrink-0 transition ${selectedId === item.id
                          ? "text-primary"
                          : "text-base-content/30"
                          }`}
                      />
                    </button>
                  </li>
                ))}

                <PaginationControls
                  currentPage={extractionPage}
                  pageSize={extractionPageSize}
                  totalPages={extractionTotalPages}
                  onPageChange={setExtractionPage}
                  onPageSizeChange={setExtractionPageSize}
                />
              </ul>
            )}
          </aside>

          {/* Right: detail panel */}
          <div>
            {selectedId && orgId && projId ? (
              <ExtractionDetailPanel
                key={selectedId}
                extractionId={selectedId}
                extractionName={names[selectedId]}
                organizationId={orgId}
                projectId={projId}
                onStatusChange={refreshList}
                onExtractionChange={setSelectedId}
              />
            ) : (
              <div className="flex h-64 items-center justify-center rounded-2xl border border-dashed border-base-300 bg-base-100 text-sm text-base-content/50">
                {t.translations.LATTICE_SELECT_EXTRACTION_PROMPT}
              </div>
            )}
          </div>
        </div>
      </section>
    </main>
  );
}
