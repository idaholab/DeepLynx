// src/features/records/api/provenanceServices.ts
"use client";

import { isAxiosError } from "axios";
import api from "@/core/api/api";
import {
  HistoricalRecordResponseDto,
  ProvenanceHistoryResponseDto,
  ProvenanceRecordResponseDto,
} from "@/shared/types/responseDTOs";
import {
  ParsedProvenanceRecord,
  ProvenanceGraphNode,
  ProvenanceHistoryResult,
  ProvenanceRecordNotFoundError,
  ProvenanceServiceError,
} from "@/features/records/types/provenanceTypes";
import { getHistoricalRecord } from "@/features/records/api/historicalRecordServices";

/**
 * Parse a provenance record's JSON-LD string into the PROV-O graph nodes
 * it describes (the @graph array), so callers get a usable object instead
 * of raw text.
 */
function parseProvenanceGraph(provenanceJson: string): ProvenanceGraphNode[] {
  let parsed: unknown;
  try {
    parsed = JSON.parse(provenanceJson);
  } catch (error) {
    throw new ProvenanceServiceError(
      `Provenance record contains invalid JSON-LD: ${
        error instanceof Error ? error.message : String(error)
      }`
    );
  }

  const graph = (parsed as { "@graph"?: unknown })?.["@graph"];
  if (!Array.isArray(graph)) {
    throw new ProvenanceServiceError(
      "Provenance record's JSON-LD document is missing a @graph array"
    );
  }

  return graph as ProvenanceGraphNode[];
}

function toParsedProvenanceRecord(
  dto: ProvenanceRecordResponseDto
): ParsedProvenanceRecord {
  return {
    ...dto,
    provenanceJson: parseProvenanceGraph(dto.provenanceJson),
  };
}

/**
 * Convert a failed request into a typed error the UI can branch on:
 * ProvenanceRecordNotFoundError for a 404, ProvenanceServiceError for
 * everything else (e.g. a 500).
 */
function toTypedError(error: unknown, fallbackMessage: string): Error {
  if (
    error instanceof ProvenanceRecordNotFoundError ||
    error instanceof ProvenanceServiceError
  ) {
    return error;
  }
  if (isAxiosError(error)) {
    const status = error.response?.status;
    if (status === 404) {
      return new ProvenanceRecordNotFoundError(error.message || fallbackMessage);
    }
    return new ProvenanceServiceError(error.message || fallbackMessage, status);
  }
  return new ProvenanceServiceError(
    error instanceof Error ? error.message : fallbackMessage
  );
}

/**
 * Get the full provenance history for a record (every provenance event
 * recorded against it, most recent first), with each record's
 * provenanceJson parsed into its PROV-O graph.
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project to which the record belongs
 * @param recordId - The ID of the record whose provenance history to retrieve
 * @returns Promise with the provenance history (message + parsed records)
 * @throws {ProvenanceRecordNotFoundError} if no record exists with that ID (404)
 * @throws {ProvenanceServiceError} for any other failure (e.g. a 500)
 */
export async function getRecordProvenanceHistory(
  organizationId: number,
  projectId: number,
  recordId: number
): Promise<ProvenanceHistoryResult> {
  try {
    const res = await api.get<ProvenanceHistoryResponseDto>(
      `/organizations/${organizationId}/projects/${projectId}/records/provenance/${recordId}/history`
    );

    return {
      message: res.data.message ?? null,
      records: res.data.records.map(toParsedProvenanceRecord),
    };
  } catch (error) {
    console.error(`Error getting provenance history for record ${recordId}:`, error);
    throw toTypedError(
      error,
      `Failed to get provenance history for record ${recordId}`
    );
  }
}

/**
 * Get a historical record by ID, with no point-in-time resolution.
 *
 * NOTE: the backend does not yet expose a lookup by a historical record's
 * own primary key. This calls the existing GET
 * .../records/historical/{recordId} route with no pointInTime, which
 * resolves by HistoricalRecords.RecordId, not by the row's own Id - so it
 * is only correct for the historicalRecordId values this feature deals in
 * today. Once a real by-PK endpoint exists, point this at that instead.
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project to which the record belongs
 * @param historicalRecordId - The ID of the historical record to retrieve
 * @returns Promise with the HistoricalRecordResponseDto
 * @throws {ProvenanceRecordNotFoundError} if no historical record exists with that ID (404)
 * @throws {ProvenanceServiceError} for any other failure (e.g. a 500)
 */
export async function getHistoricalRecordByHistoricalId(
  organizationId: number,
  projectId: number,
  historicalRecordId: number
): Promise<HistoricalRecordResponseDto> {
  try {
    return await getHistoricalRecord(organizationId, projectId, historicalRecordId);
  } catch (error) {
    throw toTypedError(
      error,
      `Failed to get historical record ${historicalRecordId}`
    );
  }
}
