export type CustomQueryRequestDto = {
  connector?: string | null;
  filter: string;
  operator: string;
  value: string;
  json?: string;
  jsonKey?: string;
  jsonValue?: string;
};

export type CreateRecordCollectionRequestDto = {
  name: string;
  description: string;
  properties: Record<string, unknown>;
  tags?: string[];
};

export type RecordCollectionQueryRequestDto = {
  search?: string;
  sensitivityLabelIds?: number[];
  tagIds?: number[];
  sort?: string;
  pageNumber?: number;
  pageSize?: number;
};

export type UpdateRecordCollectionRequestDto = {
  name?: string;
  description?: string;
  properties?: Record<string, unknown>;
};

export type RelatedRecordsRequestDto = {
  recordId?: number;
  isOrigin?: boolean;
  page?: number;
  pageSize?: number;
  hideArchived?: boolean;
};

export type CreateRoleRequestDto = {
  name: string;
  description?: string | null;
};

export type PermissionRequestDto = {
  name: string;
  description?: string | null;
  projectId?: number;
  organizationId?: number;
};

export type CreateOrganizationRequestDto = {
  name: string;
  description?: string;
  banner?: string;
  disableFileTransfer?: boolean;
};

export type UpdateOrganizationRequestDto = {
  name?: string | null;
  description?: string | null;
  defaultOrg?: boolean | null;
  banner?: string | null;
  theme?: string | null;
  createContainerPerProject?: boolean | null;
  disableFileTransfer?: boolean;
  defaultObjectStorageId?: number | null
};

export type CreateOauthApplicationRequestDto = {
  name: string;
  description?: string;
  callbackUrl: string;
  baseUrl?: string;
  appOwnerEmail?: string;
};

export type UpdateOauthApplicationRequestDto = {
  name?: string;
  description?: string;
  callbackUrl?: string;
  baseUrl?: string;
  appOwnerEmail?: string;
};

export type CreateObjectStorageRequestDto = {
  name: string;
  config: Record<string, unknown>;
  default?: boolean;
  filesDeletable?: boolean;
};

export type UpdateObjectStorageRequestDto = {
  name: string;
  default?: boolean;
  existingContainer?: boolean;
  filesDeletable?: boolean;
};

export type CreateClassRequestDto = {
  name: string;
  description: string;
  uuid?: string;
  properties?: Record<string, unknown>;
};

export type UpdateClassRequestDto = {
  name: string;
  description: string;
  uuid?: string;
  properties?: Record<string, unknown>;
};

export type CreateDataSourceRequestDto = {
  name: string;
  description?: string | null;
  abbreviation?: string | null;
  type?: string | null;
  baseUri?: string | null;
  config: Record<string, unknown>;
  default: boolean;
};

export type UpdateDataSourceRequestDto = {
  name?: string;
  description?: string | null;
  abbreviation?: string | null;
  type?: string | null;
  baseUri?: string | null;
  config?: Record<string, unknown>;
};

export type CreateEdgeRequestDto = {
  origin_id?: number;
  destination_id?: number;
  relationship_id?: number;
  relationship_name?: string;
  origin_oid?: string;
  destination_oid?: string;
};

export type UpdateEdgeRequestDto = {
  origin_id?: number;
  destination_id?: number;
  name?: string;
  relationshipId?: number;
};

export type EventsQueryRequestDTO = {
  pageNumber?: number;
  pageSize?: number;
  projectId?: number;
  organizationId?: number;
  projectName?: string;
  lastUpdatedBy?: string;
  operation?: string;
  entityType?: string;
  entityName?: string;
  dataSourceName?: string;
  startDate?: string;
  endDate?: string;
};

export type CreateEventRequestDto = {
  operation: string;
  entityType: string;
  entityId?: number;
  entityName?: string;
  projectId?: number;
  organizationId?: number;
  dataSourceId?: number;
  properties: string;
  lastUpdatedBy?: string;
};

export type CreateGroupRequestDto = {
  name: string;
  description?: string;
};

export type UpdateGroupRequestDto = {
  name?: string;
  description?: string;
};

export type CreatePermissionRequestDto = {
  name: string;
  description?: string;
  action: string;
  projectId?: number;
  organizationId?: number;
};

export type UpdatePermissionRequestDto = {
  name?: string;
  description?: string;
  action?: string;
};

export type CreateProjectRequestDto = {
  name: string;
  description?: string;
  abbreviation?: string;
  banner?: string;
};

export type UpdateProjectRequestDto = {
  organizationId: number;
  name?: string;
  description?: string;
  abbreviation?: string;
  banner?: string | null;
  filePath?: string | null;
  defaultObjectStorageId?: number | null
};

export type RecordSearchRequestDto = {
  userQuery?: string;
  tagIds?: number[];
  classIds?: number[];
  isInsightEligible?: boolean;
  embedding?: "embedded" | "pending" | "any";
  hideArchived?: boolean;
};

export type OrganizationRecordSearchRequestDto = {
  userQuery?: string;
  projectIds?: number[];
  classIds?: number[];
  tagIds?: number[];
  fileType?: string;
  includeArchived?: boolean;
  includeFacets?: boolean;
  sortField?: "relevance" | "last_updated_at" | "name" | "id";
  sortDescending?: boolean;
};

export type CreateRecordRequestDto = {
  name: string;
  description: string;
  object_storage_id?: number;
  uri?: string;
  properties: Record<string, unknown>;
  original_id: string;
  class_id?: number;
  class_name?: string;
  file_type?: string;
  tags?: string[];
  sensitivity_labels?: string[];
};

export type UpdateRecordRequestDto = {
  uri?: string;
  properties?: string;
  original_id?: string;
  name?: string;
  class_id?: number;
  class_name?: string;
  description?: string;
  object_storage_id?: number;
  file_type?: string;
};

export type CreateRelationshipRequestDto = {
  name: string;
  description?: string;
  uuid?: string;
  properties?: Record<string, unknown>;
  origin_id?: number;
  destination_id?: number;
};

export type UpdateRelationshipRequestDto = {
  name?: string;
  description?: string;
  uuid?: string;
  properties?: Record<string, unknown>;
  origin_id: number | null;
  destination_id: number | null;
};

export type UpdateRoleRequestDto = {
  name?: string | null;
  description?: string | null;
};

export type CreateTokenDto = {
  apiKey: string;
  apiSecret: string;
  expirationMinutes?: number;
};

export type CreateTagRequestDto = {
  name: string;
};
export type UpdateTagRequestDto = {
  name?: string;
};
export type CreateSensitivityLabelDto = {
  name: string;
  description?: string | null;
  permissionActions?: string[];
};

export type UpdateSensitivityLabelDto = {
  name?: string | null;
  description?: string | null;
  permissionActions?: string[];
};

export type AiModelProvider = "openai" | "anthropic" | "hpc" | "ollama";

export type AiModelType = "llm" | "vlm" | "embedding";

export type CreateAiModelConfigRequestDto = {
  server_url: string;
  model_type: AiModelType;
  model_provider: AiModelProvider;
  model_name: string;
  requires_token: boolean;
  default: boolean;
};

export type UpdateAiModelConfigRequestDto = {
  model_name?: string;
  model_type?: AiModelType;
  server_url?: string;
  requires_token?: boolean;
  default?: boolean;
};

export type CreateUserModelTokenRequestDto = {
  token: string;
  aiModelConfigId: number;
};

export type UpdateUserModelTokenRequestDto = {
  token: string;
};

export interface InviteUserToOrganizationRequestDto {
  userEmail: string;
  userName?: string;
}

export interface InviteUserToProjectRequestDto {
  userEmail: string;
  userName?: string;
  roleId?: number | string;
}

export type TriggerLatticeExtractionMode = "discovery" | "strict";

export interface TriggerLatticeExtractionRequestDTO {
  data_source_id: number;
  mode: TriggerLatticeExtractionMode;
  confidence_threshold?: number;
}

export interface SearchConditionDto {
  connector?: string;
  filter: string;
  operator: string;
  value?: string;
  json?: string;
}

export interface ExecuteSavedSearchRequest {
  filter: SearchConditionDto[];
  textSearch?: string;
}

export interface SavedSearchFilterRequest {
  name: string;
  textSearch: string;
  lastUpdatedBefore: Date | undefined;
  lastUpdatedAfter: Date | undefined;
  pageNumber?: number;
  pageSize?: number;
}

export type TriggerDagRunRequestDto = {
  dag_run_id?: string | null;
  logical_date?: string | null;
  data_interval_start?: string | null;
  data_interval_end?: string | null;
  run_after?: string | null;
  conf?: Record<string, unknown> | null;
  note?: string | null;
};

export type CreateRecordFileUploadRequestDto = {
  name: string;
  description: string;
  properties: Record<string, unknown>;
  originalId: string;
  classId?: number | null;
  className?: string | null;
  Tags?: string[];
}