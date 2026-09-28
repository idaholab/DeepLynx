// src/app/lib/client_service/permission_services.ts

import {
  CreatePermissionRequestDto,
  UpdatePermissionRequestDto,
} from "@/shared/types/requestDTOs";
import { PermissionResponseDto } from "@/shared/types/responseDTOs";
import api from "@/core/api/api";

/**
 * Get all permissions for a project
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project
 * @param labelId - Optional sensitivity label ID to filter permissions
 * @param hideArchived - Flag to hide archived permissions (default: true)
 * @returns Promise with array of PermissionResponseDto
 */
export async function getAllPermissions(
  organizationId: number,
  projectId: number,
  labelId?: number,
  hideArchived: boolean = true
): Promise<PermissionResponseDto[]> {
  try {
    const res = await api.get(
      `/organizations/${organizationId}/projects/${projectId}/permissions`,
      { params: { labelId, hideArchived } }
    );
    return res.data;
  } catch (error) {
    console.error("Error getting all permissions:", error);
    throw error;
  }
}

/**
 * Get all permissions for an organization (org-level, not project-scoped)
 * @param organizationId - The ID of the organization
 * @param hideArchived - Flag to hide archived permissions (default: true)
 * @returns Promise with array of PermissionResponseDto
 */
export async function getAllOrgPermissions(
  organizationId: number,
  hideArchived: boolean = true
): Promise<PermissionResponseDto[]> {
  try {
    const res = await api.get(`/organizations/${organizationId}/permissions`, {
      params: { hideArchived },
    });
    return res.data;
  } catch (error) {
    console.error("Error getting all org permissions:", error);
    throw error;
  }
}

/**
 * Get a specific permission by ID
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project
 * @param permissionId - The ID of the permission
 * @param hideArchived - Flag to hide archived permissions (default: true)
 * @returns Promise with PermissionResponseDto
 */
export async function getPermissionById(
  organizationId: number,
  projectId: number,
  permissionId: number,
  hideArchived: boolean = true
): Promise<PermissionResponseDto> {
  try {
    const res = await api.get(
      `/organizations/${organizationId}/projects/${projectId}/permissions/${permissionId}`,
      { params: { hideArchived } }
    );
    return res.data;
  } catch (error) {
    console.error(`Error getting permission ${permissionId}:`, error);
    throw error;
  }
}

/**
 * Create a new permission
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project
 * @param dto - The permission creation request DTO
 * @returns Promise with PermissionResponseDto
 */
export async function createPermission(
  organizationId: number,
  projectId: number,
  dto: CreatePermissionRequestDto
): Promise<PermissionResponseDto> {
  try {
    const res = await api.post(
      `/organizations/${organizationId}/projects/${projectId}/permissions`,
      dto,
      { headers: { "Content-Type": "application/json" } }
    );
    return res.data;
  } catch (error) {
    console.error("Error creating permission:", error);
    throw error;
  }
}

/**
 * Update a permission
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project
 * @param permissionId - The ID of the permission to update
 * @param dto - The permission update request DTO
 * @returns Promise with PermissionResponseDto
 */
export async function updatePermission(
  organizationId: number,
  projectId: number,
  permissionId: number,
  dto: UpdatePermissionRequestDto
): Promise<PermissionResponseDto> {
  try {
    const res = await api.put(
      `/organizations/${organizationId}/projects/${projectId}/permissions/${permissionId}`,
      dto,
      { headers: { "Content-Type": "application/json" } }
    );
    return res.data;
  } catch (error) {
    console.error(`Error updating permission ${permissionId}:`, error);
    throw error;
  }
}

/**
 * Delete a permission
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project
 * @param permissionId - The ID of the permission to delete
 * @returns Promise with success message
 */
export async function deletePermission(
  organizationId: number,
  projectId: number,
  permissionId: number
): Promise<{ message: string }> {
  try {
    const res = await api.delete(
      `/organizations/${organizationId}/projects/${projectId}/permissions/${permissionId}`
    );
    return res.data;
  } catch (error) {
    console.error(`Error deleting permission ${permissionId}:`, error);
    throw error;
  }
}

/**
 * Archive or unarchive a permission
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project
 * @param permissionId - The ID of the permission to archive/unarchive
 * @param archive - True to archive, false to unarchive
 * @returns Promise with success message
 */
export async function archivePermission(
  organizationId: number,
  projectId: number,
  permissionId: number,
  archive: boolean
): Promise<{ message: string }> {
  try {
    const res = await api.patch(
      `/organizations/${organizationId}/projects/${projectId}/permissions/${permissionId}`,
      null,
      { params: { archive } }
    );
    return res.data;
  } catch (error) {
    console.error(
      `Error ${archive ? "archiving" : "unarchiving"} permission ${permissionId}:`,
      error
    );
    throw error;
  }
}

/**
 * Get permissions for a specific role
 * @param organizationId - The ID of the organization
 * @param projectId - The ID of the project
 * @param roleId - The ID of the role whose permissions to retrieve
 * @returns Promise with array of PermissionResponseDto
 */
export async function getPermissionsForRole(
  organizationId: number,
  projectId: number,
  roleId: number
): Promise<PermissionResponseDto[]> {
  try {
    const res = await api.get(
      `/organizations/${organizationId}/projects/${projectId}/roles/${roleId}/permissions`
    );
    return res.data;
  } catch (error) {
    console.error(
      `Error getting permissions for role ${roleId} in project ${projectId}:`,
      error
    );
    throw error;
  }
}