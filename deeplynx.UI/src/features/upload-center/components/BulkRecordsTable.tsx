// src/features/upload-center/components/BulkRecordsTable.tsx
"use client";

import { useLanguage } from "@/core/providers/Language";
import type {
  ClassResponseDto,
  ObjectStorageResponseDto,
  SensitivityLabelsDto,
  TagResponseDto,
} from "@/shared/types/responseDTOs";
import { PlusIcon, TrashIcon } from "@heroicons/react/24/outline";
import {
  createEmptyRecordRow,
  type RecordRow,
  type RecordRowError,
} from "../lib/recordRows";
import CellMultiSelect from "./CellMultiSelect";
import PropertiesPopover from "./PropertiesPopover";

interface BulkRecordsTableProps {
  rows: RecordRow[];
  onChange: (rows: RecordRow[]) => void;
  availableClasses: ClassResponseDto[];
  isLoadingClasses: boolean;
  objectStorage: ObjectStorageResponseDto[];
  isLoadingObjectStorage: boolean;
  /** The project's default storage id; shown for rows that haven't picked one. */
  defaultObjectStorageId: string;
  availableTags: TagResponseDto[];
  availableLabels: SensitivityLabelsDto[];
  isLoadingTagsAndLabels: boolean;
  errors: RecordRowError[];
  disabled?: boolean;
}

const headerClass = "whitespace-nowrap text-xs font-semibold uppercase";

/**
 * One row per new record, one column per record field from the Files view
 * (name, description, class, original ID, tags, sensitivity labels, properties).
 */
export default function BulkRecordsTable({
  rows,
  onChange,
  availableClasses,
  isLoadingClasses,
  objectStorage,
  isLoadingObjectStorage,
  defaultObjectStorageId,
  availableTags,
  availableLabels,
  isLoadingTagsAndLabels,
  errors,
  disabled = false,
}: BulkRecordsTableProps) {
  const { t } = useLanguage();

  const updateRow = (index: number, patch: Partial<RecordRow>) =>
    onChange(rows.map((row, i) => (i === index ? { ...row, ...patch } : row)));

  const removeRow = (index: number) => {
    const next = rows.filter((_, i) => i !== index);
    onChange(next.length > 0 ? next : [createEmptyRecordRow()]);
  };

  const rowHasError = (index: number) =>
    errors.some((error) => error.row === index + 1);
  const rowHasMissingName = (index: number) =>
    errors.some((e) => e.row === index + 1 && e.kind === "missingName");

  return (
    <div className="space-y-3">
      <p className="text-sm text-base-content/70">
        {t.translations.UPLOAD_CENTER_RECORDS_TABLE_HELP}
      </p>

      <div className="overflow-x-auto rounded-lg border border-base-300/50 bg-base-100">
        <table className="table">
          <thead>
            <tr>
              <th className={`${headerClass} w-12`}>#</th>
              <th className={headerClass}>{t.translations.RECORD_NAME} *</th>
              <th className={headerClass}>{t.translations.DESCRIPTION}</th>
              <th className={headerClass}>{t.translations.CLASS}</th>
              <th className={headerClass}>
                {t.translations.STORAGE_DESTINATION}
              </th>
              <th className={headerClass}>
                {t.translations.UPLOAD_CENTER_ORIGINAL_ID_SOURCE_ID}
              </th>
              <th className={headerClass}>{t.translations.TAGS}</th>
              <th className={headerClass}>
                {t.translations.SENSITIVITY_LABELS}
              </th>
              <th className={headerClass}>{t.translations.PROPERTIES}</th>
              <th className="w-12" />
            </tr>
          </thead>
          <tbody>
            {rows.map((row, index) => (
              <tr
                key={index}
                className={rowHasError(index) ? "bg-error/5" : undefined}
              >
                <td className="font-mono text-xs text-base-content/60">
                  {index + 1}
                </td>
                <td>
                  <input
                    type="text"
                    className={`input input-primary min-w-48 ${rowHasMissingName(index) ? "input-error" : ""}`}
                    maxLength={500}
                    aria-label={`${t.translations.RECORD_NAME} ${index + 1}`}
                    disabled={disabled}
                    value={row.name}
                    onChange={(e) => updateRow(index, { name: e.target.value })}
                  />
                </td>
                <td>
                  <input
                    type="text"
                    className="input input-primary min-w-56"
                    maxLength={250}
                    placeholder={
                      t.translations.UPLOAD_CENTER_DESCRIPTION_PLACEHOLDER
                    }
                    aria-label={`${t.translations.DESCRIPTION} ${index + 1}`}
                    disabled={disabled}
                    value={row.description}
                    onChange={(e) =>
                      updateRow(index, { description: e.target.value })
                    }
                  />
                </td>
                <td>
                  <select
                    className="select select-primary min-w-44"
                    aria-label={`${t.translations.CLASS} ${index + 1}`}
                    value={row.classId}
                    onChange={(e) =>
                      updateRow(index, { classId: e.target.value })
                    }
                    disabled={
                      disabled ||
                      isLoadingClasses ||
                      availableClasses.length === 0
                    }
                  >
                    <option value="">
                      {isLoadingClasses
                        ? t.translations.LOADING_CLASSES
                        : availableClasses.length === 0
                          ? t.translations.NO_CLASSES_AVAILABLE
                          : t.translations.SELECT_CLASS}
                    </option>
                    {availableClasses.map((cls) => (
                      <option key={cls.id} value={String(cls.id)}>
                        {cls.name}
                      </option>
                    ))}
                  </select>
                </td>
                <td>
                  <select
                    className="select select-primary min-w-44"
                    aria-label={`${t.translations.STORAGE_DESTINATION} ${index + 1}`}
                    value={row.objectStorageId || defaultObjectStorageId}
                    onChange={(e) =>
                      updateRow(index, { objectStorageId: e.target.value })
                    }
                    disabled={
                      disabled ||
                      isLoadingObjectStorage ||
                      objectStorage.length === 0
                    }
                  >
                    <option value="">
                      {isLoadingObjectStorage
                        ? t.translations.LOADING_OBJECT_STORAGES
                        : t.translations.OBJECT_STORAGES}
                    </option>
                    {objectStorage.map((storage) => (
                      <option key={storage.id} value={String(storage.id)}>
                        {storage.name === "Instance Default"
                          ? t.translations.INSTANCE_DEFAULT
                          : storage.name}
                      </option>
                    ))}
                  </select>
                </td>
                <td>
                  <input
                    type="text"
                    className={`input input-primary min-w-44 ${errors.some((e) => e.row === index + 1 && e.kind === "duplicateOriginalId") ? "input-error" : ""}`}
                    placeholder={
                      t.translations.UPLOAD_CENTER_ORIGINAL_ID_PLACEHOLDER
                    }
                    aria-label={`${t.translations.UPLOAD_CENTER_ORIGINAL_ID_SOURCE_ID} ${index + 1}`}
                    disabled={disabled}
                    value={row.originalId}
                    onChange={(e) =>
                      updateRow(index, { originalId: e.target.value })
                    }
                  />
                </td>
                <td>
                  <CellMultiSelect
                    ariaLabel={`${t.translations.TAGS} ${index + 1}`}
                    options={availableTags.map((tag) => tag.name)}
                    selected={row.tags}
                    onChange={(tags) => updateRow(index, { tags })}
                    isLoading={isLoadingTagsAndLabels}
                    disabled={disabled}
                    emptyText={t.translations.NO_TAGS_FOUND}
                  />
                </td>
                <td>
                  <CellMultiSelect
                    ariaLabel={`${t.translations.SENSITIVITY_LABELS} ${index + 1}`}
                    options={availableLabels.map((label) => label.name)}
                    selected={row.labels}
                    onChange={(labels) => updateRow(index, { labels })}
                    isLoading={isLoadingTagsAndLabels}
                    disabled={disabled}
                    emptyText={t.translations.NO_LABELS_FOUND}
                  />
                </td>
                <td>
                  <PropertiesPopover
                    pairs={row.metadataPairs}
                    onChange={(metadataPairs) =>
                      updateRow(index, { metadataPairs })
                    }
                  />
                </td>
                <td>
                  <button
                    type="button"
                    className="btn btn-ghost btn-sm btn-square text-error hover:bg-error/10"
                    aria-label={t.translations.UPLOAD_CENTER_REMOVE_RECORD_ARIA.replace(
                      "{index}",
                      String(index + 1),
                    )}
                    disabled={disabled}
                    onClick={() => removeRow(index)}
                  >
                    <TrashIcon className="size-5" />
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <button
        type="button"
        className="btn btn-ghost btn-sm px-0 text-soft-badge-content hover:bg-transparent hover:underline"
        disabled={disabled}
        onClick={() => onChange([...rows, createEmptyRecordRow()])}
      >
        <PlusIcon className="size-5" />
        {t.translations.UPLOAD_CENTER_ADD_RECORD}
      </button>
    </div>
  );
}
