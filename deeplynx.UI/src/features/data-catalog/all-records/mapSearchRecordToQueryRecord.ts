import {
  QueryRecordViewResponseDto,
  SearchRecordResponseDto,
} from "@/shared/types/responseDTOs";

/**
 * Adapts an OpenSearch hit to the shape the Postgres query endpoint returns, so the
 * rest of the page is agnostic to which backend served the page. Tags and labels are
 * serialized to JSON strings to match what parseRecordTags expects. The index holds
 * display fields only, so uri, properties and data source are left unset.
 */
export function mapSearchRecordToQueryRecord(
  hit: SearchRecordResponseDto,
): QueryRecordViewResponseDto {
  return {
    id: hit.id,
    originalId: hit.originalId ?? null,
    name: hit.name ?? "",
    description: hit.description ?? null,
    classId: hit.classId ?? null,
    className: hit.className ?? null,
    projectId: hit.projectId,
    projectName: hit.projectName,
    fileType: hit.fileType ?? null,
    tags: JSON.stringify(hit.tags),
    labels: JSON.stringify(hit.labels),
    lastUpdatedAt: hit.lastUpdatedAt,
    lastUpdatedBy: hit.lastUpdatedBy ?? null,
    isArchived: hit.isArchived,
    highlight: hit.highlight ?? null,
  };
}
