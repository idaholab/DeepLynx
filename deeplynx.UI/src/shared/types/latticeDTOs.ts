export interface RecordLabelDTO {
  id: number;
  name: string;
}

export interface StagedClassDTO {
  id: number;
  name: string;
  validation_status: string | null;
  ontology_class_id: number | null;
  promoted_id: number | null;
  rejected: boolean;
  /** Free-form JSON object (as a string) describing this staged class's properties. Full-replace on edit. */
  properties: string | null;
}

export interface StagedRecordDTO {
  id: number;
  name: string;
  class_name: string | null;
  description: string | null;
  attributes: string | null;
  validation_status: string | null;
  ensemble_score: number;
  frequency: number;
  deeplynx_record_id: number | null;
  promoted_id: number | null;
  rejected: boolean;
  extraction_class_id: number | null;
  labels: RecordLabelDTO[];
}

export interface StagedRelationshipDTO {
  id: number;
  name: string;
  origin_class_id: number;
  destination_class_id: number;
  origin_class_name: string | null;
  destination_class_name: string | null;
  validation_status: string | null;
  ontology_relationship_id: number | null;
  promoted_id: number | null;
  rejected: boolean;
  properties: string | null;
}

export interface StagedEdgeDTO {
  id: number;
  origin_record_name: string | null;
  destination_record_name: string | null;
  relationship_name: string | null;
  validation_status: string | null;
  ensemble_score: number;
  frequency: number;
  promoted_id: number | null;
  rejected: boolean;
  origin_record_id: number | null;
  destination_record_id: number | null;
  extraction_relationship_id: number | null;
  properties: string | null;
}

export interface ExtractionListItemDTO {
  id: number;
  status: string;
  mode: string | null;
  created_by: number | null;
  project_id: number | null;
  source_record_id: number | null;
}

export interface ExtractionStagingResponseDTO {
  id: number;
  status: string;
  mode: string | null;
  properties: string | null
  failure_message: string | null;
  record_id: number | null;
  created_by: number | null;
  classes: StagedClassDTO[];
  records: StagedRecordDTO[];
  relationships: StagedRelationshipDTO[];
  edges: StagedEdgeDTO[];
}

export interface EmbeddingStatusResponseDTO {
  ontology_ready: boolean;
  class_count: number;
  embedded_class_count: number;
  relationship_count: number;
  embedded_relationship_count: number;
}

export interface PromoteExtractionRequestDto {
  class_ids: number[];
  record_ids: number[];
  relationship_ids: number[];
  edge_ids: number[];
  approve_by_status?: string[];

}

export interface ExtractionResponseDto {
  id: number;
  properties: string | null;
  created_by: number | null;
  class_count: number;
  relationship_count: number;
  record_count: number;
  edge_count: number;
}

export interface RejectExtractionRequestDto {
  class_ids: number[];
  record_ids: number[];
  relationship_ids: number[];
  edge_ids: number[];
  reject_by_status: string[] | null;
  reject_all_remaining: boolean | null;
}

/** Body for the rename-staged-item endpoints (classes, relationships, records). */
export interface RenameExtractionItemRequestDTO {
  new_name: string;
  /**
   * Classes/relationships only: when a rename collides with an existing project class/relationship
   * (by name, or by name + origin/destination class for relationships), the API responds 409 unless
   * this is set to true, in which case the staged item is merged into the existing match instead.
   * Records have no collision concept — this is ignored for record renames.
   */
  confirm_merge: boolean;
}

/** Body for the update-staged-item-properties endpoints (classes, relationships, records, edges). */
export interface UpdateExtractionItemPropertiesRequestDTO {
  /** A JSON object, serialized as a string. Full-replace semantics — overwrites whatever was there before. */
  properties: string | null;
}

export interface UpdateExtractionRecordLabelsRequestDTO {
  label_ids: number[];
}
