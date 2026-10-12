// src/features/records/api/provenanceServices.ts
"use client";

import api from "@/core/api/api";
import { ProvenanceHistoryResponseDto } from "@/shared/types/responseDTOs";
import { ProvenanceHistoryResult } from "@/features/records/types/provenanceTypes";
import { toParsedProvenanceRecord } from "@/features/records/api/provenanceParser";

/**
 * Get the full provenance history for a record, with each record's
 * provenanceJson parsed into its PROV-O graph.
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project to which the record belongs
 * @param recordId - The ID of the record whose provenance history to retrieve
 * @returns Promise with the provenance history (message + parsed records)
 */
export async function getProvenanceHistory(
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
    throw error;
  }
}
