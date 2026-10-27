import { SearchConditionDto } from "./requestDTOs";

export type ClassResponseDto = {
  id: number;
  name: string;
  description: string | null;
  uuid: string | null;
  properties?: string | null;
  projectid: number;
  lastUpdatedAt: string | null;
  lastUpdatedBy: string | null;
  isArchived: boolean;
  archivedat: string | null;
  createdby: string | null;
  createdat: string;
};

export type TokenResponseDto = {
  apiKey: string;
  apiSecret: string;
};

export type DataSourceResponseDto = {
  id: number;
  name: string;
  description: string | null;
  default: boolean;
  abbreviation: string | null;
  type: string | null;
  baseuri: string | null;
  config: Record<string, unknown> | null; // object | null
  projectid: number;
  lastUpdatedAt: string | null; // RFC 3339 or null
  lastUpdatedBy: string | null;
  isArchived: boolean;
  createdby: string | null;
  createdat: string; // RFC 3339 date-time
  archivedat: string | null; // RFC 3339 or null
};

export type RelatedRecordsResponseDto = {
  relatedRecordName: string;
  relatedRecordId: number;
  relatedRecordProjectId: number;
  relationshipName: string | null;
};

export type GroupResponseDto = {
  id: number | string;
  name: string;
  description?: string | null;
  lastUpdatedAt?: Date;
  lastUpdatedBy?: string | null;
  isArchived: boolean;
  organizationId: number | string;
  memberCount?: number;
};

export interface HistoricalRecordResponseDto {
  id: number;
  uri?: string | null;
  properties?: string | null;
  originalId?: string | null;
  name?: string | null;
  description?: string | null;
  classId?: number;
  className?: string | null;
  dataSourceId?: number;
  dataSourceName: string;
  projectId?: number;
  projectName: string;
  tags?: string | null;
  labels?: string | null;
  lastUpdatedAt: string;
  lastUpdatedBy?: string | null;
  isArchived: boolean;
  fileType?: string | null;
  fileSize?: number | null;
  objectStorageId?: number;
  objectStorageName?: string | null;
}

export type RecordResponseDto = {
  id: number | null;
  name: string;
  description?: string | null;
  uri?: string | null;
  properties?: unknown;
  objectStorageId?: number | null;
  originalId?: string | null;
  classId?: number | null;
  className?: string | null;
  dataSourceId?: number | null;
  dataSourceName?: string | null;
  projectId?: number | null;
  extractionId?: number | null;
  lastUpdatedAt?: string;
  lastUpdatedBy?: string | null;
  isArchived?: boolean;
  fileType?: string | null;
  fileSize?: number | null;
  fileContentHash?: string | null;
  tags?: { id: number | null; name: string }[];
  sensitivityLabels?: { id: number | null; name: string }[];
};

export type PaginatedResponse<T> = {
  items: T[];
  pageNumber: number;
  pageSize: number;
  totalCount: number;
  /** True when totalCount is a lower bound (counting stopped at a cap), not the exact total. */
  totalCountIsApproximate?: boolean;
  totalPages: number;
  hasPrevious: boolean;
  hasNext: boolean;
};

export type RecordCollectionTagDto = {
  id: number;
  name: string;
};

export type RecordCollectionLabelDto = {
  id: number;
  name: string;
};

export type RecordCollectionResponseDto = {
  id: number;
  name: string;
  description: string;
  properties?: string | null;
  projectId: number;
  organizationId: number;
  lastUpdatedAt: string;
  lastUpdatedBy?: number | null;
  isArchived: boolean;
  recordCount: number;
  tags?: RecordCollectionTagDto[];
  sensitivityLabels?: RecordCollectionLabelDto[];
};

export type PaginatedRecordCollectionsResponseDto =
  PaginatedResponse<RecordCollectionResponseDto>;

export type QueryRecordViewResponseDto = {
  id: number | null;
  uri?: string | null;
  properties?: unknown;
  originalId?: string | null;
  name: string;
  description?: string | null;
  classId?: number | null;
  className?: string | null;
  dataSourceId?: number | null;
  dataSourceName?: string | null;
  objectStorageId?: number | null;
  objectStorageName?: string | null;
  projectId?: number | null;
  projectName?: string | null;
  fileType?: string | null;
  fileSize?: number | null;
  tags?: string | null;
  labels?: string | null;
  lastUpdatedAt?: string;
  lastUpdatedBy?: number | null;
  isArchived?: boolean;
  /** Server-side match markers (U+E000/U+E001); present only for OpenSearch-served pages. */
  highlight?: SearchRecordHighlightDto | null;
};

export type ObjectStorageResponseDto = {
  id: number | string;
  name: string;
  type: string;
  projectId: number | string;
  organizationId: number | string;
  default: boolean;
  lastUpdatedAt: string;
  lastUpdatedBy: string;
  isArchived: boolean;
  filesDeletable: boolean;
  hasAssociatedRecords: boolean;
};

export type OrganizationResponseDto = {
  id: number | string;
  name: string;
  description?: string | null;
  lastUpdatedAt?: Date;
  lastUpdatedBy?: string | null;
  isArchived: boolean;
  logoUrl: string | undefined
  defaultOrg?: boolean;
  banner?: string;
  theme?: string;
  createContainerPerProject: boolean;
  disableFileTransfer?: boolean;
  defaultObjectStorageId?: number
};

export type PermissionResponseDto = {
  id: number | string;
  name: string;
  description?: string | null;
  action: string;
  resource?: string | null;
  isDefault: boolean;
  lastUpdatedAt?: Date;
  lastUpdatedBy?: string | null;
  isArchived: boolean;
  projectId?: number | string;
  organizationId?: number | string;
};

export type ProjectMembersDto = {
  name: string;
  memberId?: number | null;
  email: string;
  role: string;
  roleId?: number | null;
  groupId?: number | null;
  projectId: number;
};

export type ProjectResponseDto = {
  id: number | string;
  name: string;
  description?: string | null;
  abbreviation?: string | null;
  lastUpdatedAt?: Date;
  lastUpdatedBy?: string | null;
  isArchived: boolean;
  organizationId: number | string;
  banner?: string;
  defaultObjectStorageId?: number | null;
};

export type ProjectStatResponseDto = {
  classes: number;
  records: number;
  datasources: number;
};

export type RoleResponseDto = {
  id: number;
  name: string;
  description: string | null;
  lastUpdatedAt: string;
  lastUpdatedBy: number;
  isArchived: boolean;
  projectId: number;
  organizationId: number;
};

export type TagResponseDto = {
  id: number;
  name: string;
  projectId: number;
  lastUpdatedAt?: string | null;
  lastUpdatedBy?: string | null;
  isArchived: boolean;
  archivedAt?: string | null;
};

export type SensitivityLabelsDto = {
  id: number;
  name: string;
  description: string | null;
  lastUpdatedAt: string;
  lastUpdatedBy: number | null;
  isArchived: boolean;
  projectId: number | null;
  organizationId: number | null;
};

export type SensitivityLabelGrantResponseDto = {
  id: number;
  userId: number;
  userName: string;
  userEmail: string;
  labelId: number;
  grantedBy: number | null;
  grantedByName: string | null;
  grantedAt: string;
};

export type SensitivityLabelMemberAccessDto = {
  userId: number | null;
  userName: string | null;
  userEmail: string | null;
  groupId: number | null;
  groupName: string | null;
  groupMembers: {
    userId: number;
    userName: string;
    userEmail: string;
  }[] | null;
  permissions: {
    grantId: number;
    labelPermissionId: number | null;
    labelPermissionName: string | null;
    labelPermissionDescription: string | null;
    grantedAt: string;
    grantedBy: number | null;
  }[];
};

export type SensitivityLabelPermissionFlagDto = {
  permissionId: number;
  permissionName: string;
  hasPermission: boolean;
};

export type SensitivityLabelGroupPermissionFlagsDto = {
  groupId: number;
  groupName: string;
  permissions: SensitivityLabelPermissionFlagDto[];
};

export type SensitivityLabelUserAccessDto = {
  userId: number;
  labelId: number;
  totalPermissions: SensitivityLabelPermissionFlagDto[];
  userPermissions: SensitivityLabelPermissionFlagDto[];
  groupPermissions: SensitivityLabelGroupPermissionFlagsDto[];
};

export type SensitivityLabelPermissionActionResponseDto = {
  id: number;
  name: string;
  description: string | null;
};

export type GroupSensitivityLabelResponseDto = {
  id: number;
  groupId: number;
  groupName: string;
  labelId: number;
  grantedBy: number | null;
  grantedByName: string | null;
  grantedAt: string;
};

export type SensitivityLabelPermissionResponseDto = {
  id: number;
  labelId: number;
  action: string;
  name: string;
  description: string | null;
  lastUpdatedAt: string;
  lastUpdatedBy: number | null;
  isArchived: boolean;
};

export type UserResponseDto = {
  id: number;
  name: string;
  email: string;
  username: string;
  accountType: "standard" | "service" | "test";
  isSysAdmin: boolean;
  isOrgAdmin?: boolean | null;
  isArchived: boolean;
  isActive: boolean;
  lastLogin?: string | null;
  role?: string;
  type: "user";
};

export type UserActivityCountsDto = {
  activeLast24Hours: number;
  activeLast7Days: number;
  activeLast30Days: number;
  generatedAt: string;
};

export type UserAdminInfoDto = {
  id: number;
  name: string;
  email: string;
  username: string | null;
  isSysAdmin: boolean;
  isArchived: boolean;
  isActive: boolean;
  isOrgAdmin: boolean | null;
  isProjectAdmin: boolean | null;
};

export type PendingInviteDto = {
  id: number;
  email: string;
  invitedAt: string;
  expiresAt: string;
  projectId?: number;
  projectName?: string;
  roleId?: number;
  roleName?: string;
  status: "pending" | "expired";
};

export type GraphResponseDto = {
  nodes: Array<{
    id: number;
    label: string;
    type: string;
  }>;
  links: Array<{
    source: number;
    target: number;
    relationshipId: number;
    relationshipName: string | null;
    edgeId: number;
  }>;
};

export type OauthApplicationResponseDto = {
  id: number;
  clientId: string;
  name: string;
  description?: string;
  callbackUrl: string;
  baseUrl?: string;
  appOwnerEmail?: string;
  isArchived: boolean;
  lastUpdatedAt: string;
  lastUpdatedBy?: number;
};

export type OauthApplicationSecureResponseDto = {
  name: string;
  clientId: string;
  clientSecretRaw: string;
};

export type DeviceVerificationLookupResponseDto = {
  user_code: string;
  client_id: string;
  application_name: string;
  scope?: string | null;
  expires_at: string;
  status: string;
};

export type PaginatedEventsResponseDto = PaginatedResponse<EventResponseDto>;

export type EventResponseDto = {
  id: number;
  operation: string;
  entityType: string;
  entityId?: number | null;
  projectId: number;
  organizationId?: number | null;
  organizationName: string;
  dataSourceId?: number | null;
  properties?: JSON | string | null;
  projectName?: string | null;
  entityName?: string | null;
  dataSourceName?: string | null;
  lastUpdatedAt?: string | null;
  lastUpdatedBy?: number | null;
  lastUpdatedByUserName?: string | null;
};

export type EdgeResponseDto = {
  id: number;
  originId: number;
  destinationId: number;
  relationshipId?: number;
  dataSourceId: number;
  projectId: number;
  lastUpdatedAt: string;
  lastUpdatedBy?: number;
  isArchived: boolean;
};

export type RelationshipResponseDto = {
  id: number;
  name: string;
  description?: string;
  uuid?: string;
  properties?: string | null;
  projectId: number;
  lastUpdatedAt: string;
  lastUpdatedBy?: number;
  isArchived: boolean;
  originId?: number;
  destinationId?: number;
};

export type ProjectMemberResponseDto = {
  name: string;
  memberId?: number;
  email: string;
  role?: string;
  roleId?: number;
  type: string;
  isProjectAdmin?: boolean;
};

export type AiModelConfigResponseDto = {
  id: number;
  organizationId: number;
  projectId?: number | null;
  serverUrl: string;
  modelProvider: string;
  modelName: string;
  modelType: string;
  requiresToken: boolean;
  default: boolean;
  isArchived: boolean;
  lastUpdatedAt: string;
  lastUpdatedBy?: number | null;
  token?: string | null;
};

export type UserModelTokenResponseDto = {
  id: number;
  userId: number;
  aiModelConfigId: number;
  token: string;
  lastUpdatedAt: string;
};

export interface TriggerLatticeExtractionResponseDTO {
  extraction_id: number;
}

export interface QueryRecordCountResponseDto {
  totalCount: number;
  isExact: boolean;
}

export interface SavedSearchesResponseDto {
  id: number;
  name: string;
  lastUpdatedAt: Date;
  query: {
    textSearch?: string;
    filter: SearchConditionDto[] | null;
  };
}

export type PaginatedSavedSearchesResponseDto =
  PaginatedResponse<SavedSearchesResponseDto>;

export type AirflowDagTagResponseDto = {
  name: string;
};

export type AirflowDagResponseDto = {
  dag_id: string;
  dag_display_name?: string | null;
  description?: string | null;
  is_paused: boolean;
  is_active: boolean;
  owners: string[];
  tags: AirflowDagTagResponseDto[];
  timetable_description?: string | null;
  params?: Record<string, unknown> | null;
};

export type AirflowDagListResponseDto = {
  dags: AirflowDagResponseDto[];
  total_entries: number;
};

export type AirflowDagRunResponseDto = {
  dag_run_id?: string | null;
  dag_id: string;
  dag_display_name?: string | null;
  logical_date?: string | null;
  queued_at?: string | null;
  start_date?: string | null;
  end_date?: string | null;
  duration?: number | null;
  data_interval_start?: string | null;
  data_interval_end?: string | null;
  run_after?: string | null;
  last_scheduling_decision?: string | null;
  run_type?: string | null;
  state?: string | null;
  triggered_by?: string | null;
  triggering_user_name?: string | null;
  conf?: Record<string, unknown> | null;
  note?: string | null;
  bundle_version?: string | null;
};

export type ProvenanceRecordResponseDto = {
  id: number;
  recordId: number;
  historicalRecordId: number;
  organizationId: number;
  projectId: number;
  provId: string;
  fileContentHash: string | null;
  provenanceJson: string;
  signature: string | null;
  previousHash: string | null;
  chainHash: string | null;
  createdAt: string;
};

export type ProvenanceHistoryResponseDto = {
  message: string | null;
  records: ProvenanceRecordResponseDto[];
};

export type SearchSuggestionsResponseDto = {
  suggestions: string[];
};

export type SearchRecordRefResponseDto = {
  id: number;
  name: string;
};

export type SearchRecordHighlightDto = {
  name?: string | null;
  description?: string | null;
  className?: string | null;
};

export type SearchRecordResponseDto = {
  id: number;
  score?: number | null;
  originalId?: string | null;
  name?: string | null;
  description?: string | null;
  classId?: number | null;
  className?: string | null;
  projectId: number;
  projectName: string;
  organizationId: number;
  fileType?: string | null;
  tags: SearchRecordRefResponseDto[];
  labels: SearchRecordRefResponseDto[];
  lastUpdatedAt: string;
  lastUpdatedBy?: number | null;
  isArchived: boolean;
  highlight?: SearchRecordHighlightDto | null;
};

export type SearchFacetBucketDto = {
  value: string;
  count: number;
};

export type SearchFacetsDto = {
  classId: SearchFacetBucketDto[];
  fileType: SearchFacetBucketDto[];
  tagId: SearchFacetBucketDto[];
  isArchived: SearchFacetBucketDto[];
};

export type SearchRecordSearchResponseDto = {
  results: PaginatedResponse<SearchRecordResponseDto>;
  facets?: SearchFacetsDto | null;
};
