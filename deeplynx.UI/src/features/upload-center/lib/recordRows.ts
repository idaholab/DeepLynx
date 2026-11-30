// src/features/upload-center/lib/recordRows.ts
import {
  EMPTY_KEY_VALUE_PAIR,
  keyValuePairsToProperties,
  type KeyValuePair,
} from "../components/KeyValueEditor";
import type { BulkRecord } from "../types/bulkUploadTypes";

/** One editable row of the Records table; every column maps to a bulk record field. */
export type RecordRow = {
  name: string;
  description: string;
  originalId: string;
  classId: string; // integer if provided
  objectStorageId: string; // "" means use the project's default storage
  tags: string[];
  labels: string[];
  metadataPairs: KeyValuePair[];
};

export const createEmptyRecordRow = (): RecordRow => ({
  name: "",
  description: "",
  originalId: "",
  classId: "",
  objectStorageId: "",
  tags: [],
  labels: [],
  metadataPairs: [{ ...EMPTY_KEY_VALUE_PAIR }],
});

export type RecordRowError =
  | { row: number; kind: "missingName" }
  | { row: number; kind: "duplicateOriginalId"; id: string };

/** Rows the user has not touched are ignored, so a spare blank row never blocks upload. */
export const isRecordRowBlank = (row: RecordRow) =>
  !row.name.trim() &&
  !row.description.trim() &&
  !row.originalId.trim() &&
  !row.classId &&
  !row.objectStorageId &&
  row.tags.length === 0 &&
  row.labels.length === 0 &&
  Object.keys(keyValuePairsToProperties(row.metadataPairs)).length === 0;

/** Name is the only required field; original IDs must be unique within the batch. */
export function validateRecordRows(rows: RecordRow[]): RecordRowError[] {
  const errors: RecordRowError[] = [];
  const seen = new Map<string, number>();

  rows.forEach((row, index) => {
    if (isRecordRowBlank(row)) return;
    const rowNumber = index + 1;

    if (!row.name.trim()) errors.push({ row: rowNumber, kind: "missingName" });

    const originalId = row.originalId.trim();
    if (originalId) {
      if (seen.has(originalId)) {
        errors.push({
          row: rowNumber,
          kind: "duplicateOriginalId",
          id: originalId,
        });
      }
      seen.set(originalId, rowNumber);
    }
  });

  return errors;
}

/**
 * Builds the bulk payload records. Description falls back to the name and a blank
 * original ID is generated, matching the single-file upload behavior.
 */
export function recordRowsToBulkRecords(
  rows: RecordRow[],
  context: {
    projectId: number;
    dataSourceId: number;
    organizationId: number;
    /** Storage used for rows that did not pick one (the project's default). */
    defaultObjectStorageId?: number;
  },
): BulkRecord[] {
  return rows
    .filter((row) => !isRecordRowBlank(row))
    .map((row) => {
      const name = row.name.trim();
      const classId = row.classId ? Number(row.classId) : null;
      const rowStorageId = row.objectStorageId
        ? Number(row.objectStorageId)
        : context.defaultObjectStorageId;
      return {
        name,
        description: row.description.trim() || name,
        original_id: row.originalId.trim() || crypto.randomUUID(),
        properties: keyValuePairsToProperties(row.metadataPairs),
        class_id: classId !== null && Number.isInteger(classId) ? classId : null,
        object_storage_id:
          rowStorageId !== undefined && Number.isInteger(rowStorageId)
            ? rowStorageId
            : null,
        tags: row.tags,
        sensitivity_labels: row.labels,
        data_source_id: context.dataSourceId,
        project_id: context.projectId,
        organization_id: context.organizationId,
        is_archived: false,
        last_updated_at: new Date().toISOString(),
      };
    });
}
