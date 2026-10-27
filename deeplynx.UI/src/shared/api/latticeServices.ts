"use client";

import { TriggerLatticeExtractionRequestDTO } from "@/shared/types/requestDTOs";
import { PaginatedResponse, TriggerLatticeExtractionResponseDTO } from "@/shared/types/responseDTOs";
import {
  EmbeddingStatusResponseDTO,
  ExtractionListItemDTO,
  ExtractionStagingResponseDTO,
  PromoteExtractionRequestDto,
  ExtractionResponseDto,
  RejectExtractionRequestDto,
  RenameExtractionItemRequestDTO,
  UpdateExtractionItemPropertiesRequestDTO,
  UpdateExtractionRecordLabelsRequestDTO,
} from "@/shared/types/latticeDTOs";
import api from "@/core/api/api";

export async function triggerLatticeExtraction(
  organizationId: number,
  projectId: number,
  recordId: number,
  dto: TriggerLatticeExtractionRequestDTO,
): Promise<TriggerLatticeExtractionResponseDTO> {
  try {
    const res = await api.post(
      `/organizations/${organizationId}/projects/${projectId}/records/${recordId}/trigger`,
      null,
      {
        params: {
          mode: dto.mode,
          ...(dto.confidence_threshold !== undefined
            ? { confidenceThreshold: dto.confidence_threshold }
            : {}),
        },
      },
    );

    return res.data;
  } catch (error) {
    console.error("Error triggering Lattice extraction:", error);
    throw error;
  }
}

export async function listExtractions(
  organizationId: number,
  projectId: number,
  pageNumber: number = 1,
  pageSize: number = -1
): Promise<PaginatedResponse<ExtractionListItemDTO>> {
  const res = await api.get(
    `/organizations/${organizationId}/projects/${projectId}/extractions`,
    { params: {pageNumber, pageSize}}
  );
  return res.data;
}

export async function getExtractionStaging(
  organizationId: number,
  projectId: number,
  extractionId: number,
): Promise<ExtractionStagingResponseDTO> {
  const res = await api.get(
    `/organizations/${organizationId}/projects/${projectId}/extractions/${extractionId}/staging`,
  );
  return res.data;
}

export async function getEmbeddingStatus(
  organizationId: number,
  projectId: number,
): Promise<EmbeddingStatusResponseDTO> {
  const res = await api.get(
    `/organizations/${organizationId}/projects/${projectId}/extractions/embedding-status`,
  );
  return res.data;
}

export async function queueOntologyEmbeddings(
  organizationId: number,
  projectId: number,
): Promise<void> {
  await api.post(
    `/organizations/${organizationId}/projects/${projectId}/extractions/embed-ontology`,
  );
}

export async function promoteExtraction(
  organizationId: number,
  projectId: number,
  extractionId: number,
  dto: PromoteExtractionRequestDto,
): Promise<ExtractionResponseDto> {
  const res = await api.post(
    `/organizations/${organizationId}/projects/${projectId}/extractions/${extractionId}/promote`,
    dto,
  );
  return res.data;
}

export async function rejectExtraction(
  organizationId: number,
  projectId: number,
  extractionId: number,
  dto: RejectExtractionRequestDto,
): Promise<ExtractionResponseDto> {
  const res = await api.post(
    `/organizations/${organizationId}/projects/${projectId}/extractions/${extractionId}/reject`,
    dto,
  );
  return res.data;
}

// --- Staged item editing (rename + properties) ---------------------------------------------------

export async function renameExtractionClass(
  organizationId: number,
  projectId: number,
  extractionId: number,
  classId: number,
  dto: RenameExtractionItemRequestDTO,
): Promise<ExtractionStagingResponseDTO> {
  const res = await api.patch(
    `/organizations/${organizationId}/projects/${projectId}/extractions/${extractionId}/classes/${classId}/rename`,
    dto,
  );
  return res.data;
}

export async function renameExtractionRelationship(
  organizationId: number,
  projectId: number,
  extractionId: number,
  relationshipId: number,
  dto: RenameExtractionItemRequestDTO,
): Promise<ExtractionStagingResponseDTO> {
  const res = await api.patch(
    `/organizations/${organizationId}/projects/${projectId}/extractions/${extractionId}/relationships/${relationshipId}/rename`,
    dto,
  );
  return res.data;
}

export async function renameExtractionRecord(
  organizationId: number,
  projectId: number,
  extractionId: number,
  recordId: number,
  dto: RenameExtractionItemRequestDTO,
): Promise<ExtractionStagingResponseDTO> {
  const res = await api.patch(
    `/organizations/${organizationId}/projects/${projectId}/extractions/${extractionId}/records/${recordId}/rename`,
    dto,
  );
  return res.data;
}

export async function updateExtractionClassProperties(
  organizationId: number,
  projectId: number,
  extractionId: number,
  classId: number,
  dto: UpdateExtractionItemPropertiesRequestDTO,
): Promise<ExtractionStagingResponseDTO> {
  const res = await api.patch(
    `/organizations/${organizationId}/projects/${projectId}/extractions/${extractionId}/classes/${classId}/properties`,
    dto,
  );
  return res.data;
}

export async function updateExtractionRelationshipProperties(
  organizationId: number,
  projectId: number,
  extractionId: number,
  relationshipId: number,
  dto: UpdateExtractionItemPropertiesRequestDTO,
): Promise<ExtractionStagingResponseDTO> {
  const res = await api.patch(
    `/organizations/${organizationId}/projects/${projectId}/extractions/${extractionId}/relationships/${relationshipId}/properties`,
    dto,
  );
  return res.data;
}

export async function updateExtractionRecordProperties(
  organizationId: number,
  projectId: number,
  extractionId: number,
  recordId: number,
  dto: UpdateExtractionItemPropertiesRequestDTO,
): Promise<ExtractionStagingResponseDTO> {
  const res = await api.patch(
    `/organizations/${organizationId}/projects/${projectId}/extractions/${extractionId}/records/${recordId}/properties`,
    dto,
  );
  return res.data;
}

export async function updateExtractionRecordLabels(
  organizationId: number,
  projectId: number,
  extractionId: number,
  recordId: number,
  dto: UpdateExtractionRecordLabelsRequestDTO,
): Promise<ExtractionStagingResponseDTO> {
  const res = await api.patch(
    `/organizations/${organizationId}/projects/${projectId}/extractions/${extractionId}/records/${recordId}/labels`,
    dto,
  );
  return res.data;
}

export async function updateExtractionEdgeProperties(
  organizationId: number,
  projectId: number,
  extractionId: number,
  edgeId: number,
  dto: UpdateExtractionItemPropertiesRequestDTO,
): Promise<ExtractionStagingResponseDTO> {
  const res = await api.patch(
    `/organizations/${organizationId}/projects/${projectId}/extractions/${extractionId}/edges/${edgeId}/properties`,
    dto,
  );
  return res.data;
}
