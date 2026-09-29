// src/core/router/paths.ts
//
// Single source of truth for the hierarchical `/organizations/:orgId/...`
// URL scheme. Every navigation call site (Link/useRouter().push) should
// build its target through one of these instead of hand-writing a template
// literal — see routes.tsx for the route definitions these correspond to.
// Query strings are layered on by the caller; these builders only own path
// segments.

type Id = string | number;

export function organizationPath(orgId: Id): string {
  return `/organizations/${orgId}`;
}

export function allRecordsPath(orgId: Id): string {
  return `${organizationPath(orgId)}/data_catalog/all_records`;
}

export function queryBuilderPath(orgId: Id): string {
  return `${organizationPath(orgId)}/data_catalog/query_builder`;
}

export function eventManagementPath(orgId: Id): string {
  return `${organizationPath(orgId)}/event_management`;
}

export function projectPath(orgId: Id, projectId: Id): string {
  return `${organizationPath(orgId)}/projects/${projectId}`;
}

export function projectSettingsPath(orgId: Id, projectId: Id): string {
  return `${projectPath(orgId, projectId)}/project_settings`;
}

export function projectRolesPath(orgId: Id, projectId: Id): string {
  return `${projectSettingsPath(orgId, projectId)}/project_roles`;
}

export function newProjectRolePath(orgId: Id, projectId: Id): string {
  return `${projectRolesPath(orgId, projectId)}/new_role`;
}

export function projectManagementPath(orgId: Id, projectId: Id): string {
  return `${projectPath(orgId, projectId)}/project_management`;
}

export function recordPath(orgId: Id, projectId: Id, recordId: Id): string {
  return `${projectPath(orgId, projectId)}/records/${recordId}`;
}

export function recordCollectionsPath(orgId: Id, projectId: Id): string {
  return `${projectPath(orgId, projectId)}/record_collections`;
}

export function recordCollectionPath(orgId: Id, projectId: Id, collectionId: Id): string {
  return `${recordCollectionsPath(orgId, projectId)}/${collectionId}`;
}

export function newRecordCollectionPath(orgId: Id, projectId: Id): string {
  return `${recordCollectionsPath(orgId, projectId)}/new_collection`;
}

export function uploadCenterPath(orgId: Id, projectId: Id): string {
  return `${projectPath(orgId, projectId)}/upload_center`;
}

export function runPath(orgId: Id, projectId: Id): string {
  return `${projectPath(orgId, projectId)}/run`;
}

export function latticeDecisionsPath(orgId: Id, projectId: Id): string {
  return `${projectPath(orgId, projectId)}/lattice/decisions`;
}

export function dataSchemaPath(orgId: Id, projectId: Id): string {
  return `${projectPath(orgId, projectId)}/data_schema`;
}

export function projectInsightPath(orgId: Id, projectId: Id): string {
  return `${projectPath(orgId, projectId)}/project_insight`;
}
