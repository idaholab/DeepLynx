// src/features/projects/management/roles-and-permissions/ProjectRolesAndPermissions.tsx

"use client";

import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import {
  archiveRole,
  createRole,
  getAllRoles,
  setPermissionsForRole,
  updateRole,
} from "@/shared/api/roleServices";
import { useCallback, useEffect, useRef, useState } from "react";

import {
  PermissionResponseDto,
  RoleResponseDto,
} from "@/shared/types/responseDTOs";
import {
  CreateRoleRequestDto,
  UpdateRoleRequestDto,
} from "@/shared/types/requestDTOs";

import { useLanguage } from "@/core/providers/Language";
import { useToast } from "@/core/providers/ToastProvider";
import {
  getAllPermissions,
  getPermissionsForRole,
} from "@/shared/api/permissionServices";
import { LockClosedIcon } from "@heroicons/react/24/outline";
import MatrixViewLayout from "./MatrixViewLayout";
import ProjectCreateRoleModal from "./ProjectCreateRoleModal";
import ProjectDeleteRoleModal from "./ProjectDeleteRoleModal";
import ProjectEditRoleModal from "./ProjectEditRoleModal";
import SplitViewLayout from "./SplitViewLayout";

/* -------------------------------------------------------------------------- */
/*                                   Types                                    */
/* -------------------------------------------------------------------------- */

interface ProjectRolesAndPermissionsProps {
  initialRoles: RoleResponseDto[];
  initialPermissions: PermissionResponseDto[];
  projectId: number;
  rolesLocked?: boolean;
}

export interface PermissionCategory {
  id: string;
  label: string;
  permissions: PermissionResponseDto[];
}

/* -------------------------------------------------------------------------- */
/*                           ProjectRolesAndPermissions                       */
/* -------------------------------------------------------------------------- */

const ProjectRolesAndPermissions = ({
  initialRoles,
  initialPermissions,
  projectId,
  rolesLocked = false,
}: ProjectRolesAndPermissionsProps) => {
  /* ------------------------------------------------------------------------ */
  /*                               Core State                                */
  /* ------------------------------------------------------------------------ */

  const [activeLayout, setActiveLayout] = useState<"split-view" | "matrix">(
    "split-view",
  );
  const [selectedRoleId, setSelectedRoleId] = useState<number | null>(
    initialRoles[0]?.id || null,
  );
  const [roles, setRoles] = useState<RoleResponseDto[]>(initialRoles);
  const [permissions, setPermissions] =
    useState<PermissionResponseDto[]>(initialPermissions);

  const [rolePermissions, setRolePermissions] = useState<
    Record<number, PermissionResponseDto[]>
  >({});
  const [isLoadingPermissions, setIsLoadingPermissions] = useState(false);
  const [initialLoadComplete, setInitialLoadComplete] = useState(false);

  const { organization } = useOrganizationSession();

  const { t } = useLanguage();

  const [activeTab, setActiveTab] = useState<"active" | "archived">("active");
  const { showToast } = useToast();

  /* ------------------------------------------------------------------------ */
  /*                           Context: Project                               */
  /* ------------------------------------------------------------------------ */

  const { project } = useProjectSession();

  /* ------------------------------------------------------------------------ */
  /*                        Permissions Refetch Helper                        */
  /* ------------------------------------------------------------------------ */

  const refetchAllPermissions = useCallback(async () => {
    if (!organization?.organizationId || !project?.projectId) return;

    try {
      const latestPermissions = await getAllPermissions(
        organization.organizationId as number,
        project.projectId as number,
        undefined,
        true,
      );
      setPermissions(latestPermissions);
    } catch (error) {
      console.error("Error refetching permissions:", error);
      showToast("error", "Failed to reload permissions");
    }
  }, [organization?.organizationId, project?.projectId]);

  /* ------------------------------------------------------------------------ */
  /*                             Create Role Modal                            */
  /* ------------------------------------------------------------------------ */

  const [isCreateModalOpen, setIsCreateModalOpen] = useState(false);

  const handleCreateRole = async (data: {
    name: string;
    description: string | null;
  }) => {
    if (!organization?.organizationId) {
      throw new Error("No organization selected");
    }

    const dto: CreateRoleRequestDto = {
      name: data.name,
      description: data.description,
    };

    try {
      const newRole = await createRole(
        organization.organizationId as number,
        project?.projectId as number,
        dto,
      );

      await refetchAllPermissions();

      const userRole = roles.find((r) => r.name === "User");
      if (userRole && rolePermissions[userRole.id]) {
        const userPermissionIds = rolePermissions[userRole.id].map((p) =>
          Number(p.id),
        );

        await setPermissionsForRole(
          organization.organizationId as number,
          project?.projectId as number,
          newRole.id,
          userPermissionIds,
          false,
        );

        setRolePermissions((prev) => ({
          ...prev,
          [newRole.id]: rolePermissions[userRole.id],
        }));
      }

      setRoles((prev) => [...prev, newRole]);
      setSelectedRoleId(newRole.id);
      showToast("success", "Created new role");
    } catch (error) {
      console.error("Error creating role:", error);
      showToast("error", "Failed to create new role");
      throw error;
    }
  };

  /* ------------------------------------------------------------------------ */
  /*                              Edit Role Modal                             */
  /* ------------------------------------------------------------------------ */

  const [isEditModalOpen, setIsEditModalOpen] = useState(false);
  const [roleToEdit, setRoleToEdit] = useState<RoleResponseDto | null>(null);

  const handleUpdateRole = async (
    roleId: number,
    name?: string | null,
    description?: string | null,
  ) => {
    try {
      const dto: UpdateRoleRequestDto = { name, description };
      const updatedRole = await updateRole(
        organization?.organizationId as number,
        project?.projectId as number,
        roleId,
        dto,
      );

      setRoles((prev) =>
        prev.map((role) => (role.id === roleId ? updatedRole : role)),
      );
      showToast("success", "Role updated successfully");
    } catch (error) {
      console.error("Error updating role:", error);
      showToast("error", "Failed to upload Role");
      throw error;
    }
  };

  const handleEditClick = (role: RoleResponseDto) => {
    setRoleToEdit(role);
    setIsEditModalOpen(true);
  };

  const handleCloseEditModal = () => {
    setIsEditModalOpen(false);
    setRoleToEdit(null);
  };

  /* ------------------------------------------------------------------------ */
  /*                      Archive/Unarchive Role Modal                        */
  /* ------------------------------------------------------------------------ */

  const [isDeleteModalOpen, setIsDeleteModalOpen] = useState(false);
  const [roleToDelete, setRoleToDelete] = useState<RoleResponseDto | null>(
    null,
  );

  const handleDeleteRole = async () => {
    if (!roleToDelete) return;

    try {
      await archiveRole(
        organization?.organizationId as number,
        project?.projectId as number,
        roleToDelete.id,
      );

      // Mark as archived
      setRoles((prev) =>
        prev.map((role) =>
          role.id === roleToDelete.id ? { ...role, isArchived: true } : role,
        ),
      );

      // Re-select a fallback role if needed
      if (selectedRoleId === roleToDelete.id) {
        const remainingActiveRoles = roles.filter(
          (role) => role.id !== roleToDelete.id && !role.isArchived,
        );
        setSelectedRoleId(remainingActiveRoles[0]?.id || null);
      }

      showToast("success", "Role archived successfully");
    } catch (error) {
      console.error("Error archiving role:", error);
      showToast("error", "Failed to archive role");
      throw error;
    }
  };

  const handleDeleteClick = (role: RoleResponseDto) => {
    setRoleToDelete(role);
    setIsDeleteModalOpen(true);
  };

  const handleCloseDeleteModal = () => {
    setIsDeleteModalOpen(false);
    setRoleToDelete(null);
  };

  const handleUnarchiveRole = async (role: RoleResponseDto) => {
    try {
      await archiveRole(
        organization?.organizationId as number,
        project?.projectId as number,
        role.id,
        false,
      );

      setRoles((prev) =>
        prev.map((r) => (r.id === role.id ? { ...r, isArchived: false } : r)),
      );

      if (selectedRoleId === role.id) {
        setSelectedRoleId(null);
      }

      showToast("success", "Role restored successfully");
    } catch (error) {
      console.error("Error unarchiving role:", error);
      showToast("error", "Failed to restore role");
    }
  };

  const visibleRoles = roles.filter((role) =>
    activeTab === "active" ? !role.isArchived : role.isArchived,
  );

  const handleTabChange = (tab: "active" | "archived") => {
    setActiveTab(tab);
    const firstInTab = roles.find((role) =>
      tab === "active" ? !role.isArchived : role.isArchived,
    );
    setSelectedRoleId(firstInTab?.id || null);
  };

  /* ------------------------------------------------------------------------ */
  /*                    Single-Role Permission Editing State                  */
  /* ------------------------------------------------------------------------ */

  const [isEditingPermissions, setIsEditingPermissions] = useState(false);
  const [tempPermissions, setTempPermissions] = useState<Set<number>>(
    new Set(),
  );

  const handleStartEditingPermissions = () => {
    if (!currentRole) return;

    // Only allow editing for project-specific roles.
    if (isOrganizationRole(currentRole)) {
      showToast("error", "Cannot edit permissions for inherited roles");
      return;
    }

    const currentPermissionIds =
      rolePermissions[currentRole.id]?.map((p) => Number(p.id)) || [];

    setTempPermissions(new Set(currentPermissionIds));
    setIsEditingPermissions(true);
  };

  const handleTogglePermission = (permissionId: number) => {
    setTempPermissions((prev) => {
      const next = new Set(prev);
      if (next.has(permissionId)) {
        next.delete(permissionId);
      } else {
        next.add(permissionId);
      }
      return next;
    });
  };

  const handleSavePermissions = async () => {
    if (!currentRole) return;

    try {
      await setPermissionsForRole(
        organization?.organizationId as number,
        project?.projectId as number,
        currentRole.id,
        Array.from(tempPermissions),
        isOrganizationRole(currentRole),
      );

      const updatedPerms = permissions.filter((p) =>
        tempPermissions.has(Number(p.id)),
      );

      setRolePermissions((prev) => ({
        ...prev,
        [currentRole.id]: updatedPerms,
      }));

      setIsEditingPermissions(false);
      showToast("success", "Permissions updated successfully");
    } catch (error) {
      console.error("Error updating permissions:", error);
      showToast("error", "Failed to update permissions");
      throw error;
    }
  };

  const handleCancelEditingPermissions = () => {
    setIsEditingPermissions(false);
    setTempPermissions(new Set());
  };

  /* ------------------------------------------------------------------------ */
  /*                             Role Selection                               */
  /* ------------------------------------------------------------------------ */

  const handleRoleSelection = (roleId: number) => {
    if (isEditingPermissions) {
      showToast(
        "error",
        "Please save or cancel your changes before switching roles",
      );
      return;
    }
    setSelectedRoleId(roleId);
  };

  /* ------------------------------------------------------------------------ */
  /*                      Matrix (All Roles/Perms) Editing                    */
  /* ------------------------------------------------------------------------ */

  const tableContainerRef = useRef<HTMLDivElement | null>(null);
  const [isEditingMatrix, setIsEditingMatrix] = useState(false);
  const [matrixTempPermissions, setMatrixTempPermissions] = useState<
    Record<number, Set<number>>
  >({});

  const handleStartEditingMatrix = () => {
    const initialMatrix: Record<number, Set<number>> = {};

    roles.forEach((role) => {
      const rolePerms =
        rolePermissions[role.id]?.map((p) => Number(p.id)) || [];
      initialMatrix[role.id] = new Set(rolePerms);
    });

    setMatrixTempPermissions(initialMatrix);
    setIsEditingMatrix(true);
  };

  const handleToggleMatrixPermission = (
    roleId: number,
    permissionId: number,
  ) => {
    const scrollTop = tableContainerRef.current?.scrollTop || 0;
    const scrollLeft = tableContainerRef.current?.scrollLeft || 0;

    setMatrixTempPermissions((prev) => {
      const updated = { ...prev };
      if (!updated[roleId]) {
        updated[roleId] = new Set();
      }

      const roleSet = new Set(updated[roleId]);
      if (roleSet.has(permissionId)) {
        roleSet.delete(permissionId);
      } else {
        roleSet.add(permissionId);
      }

      updated[roleId] = roleSet;
      return updated;
    });

    // Preserve scroll after re-render
    requestAnimationFrame(() => {
      if (tableContainerRef.current) {
        tableContainerRef.current.scrollTop = scrollTop;
        tableContainerRef.current.scrollLeft = scrollLeft;
      }
    });
  };

  const handleSaveMatrixPermissions = async () => {
    try {
      // Only update project-specific roles.
      const projectRolesToUpdate = roles.filter((role) => isProjectRole(role));

      const updatePromises = projectRolesToUpdate.map((role) => {
        const newPermissions = Array.from(matrixTempPermissions[role.id] || []);
        return setPermissionsForRole(
          organization?.organizationId as number,
          project?.projectId as number,
          role.id,
          newPermissions,
          false,
        );
      });

      await Promise.all(updatePromises);

      const updatedRolePermissions: Record<number, PermissionResponseDto[]> =
        {};
      projectRolesToUpdate.forEach((role) => {
        const permIds = matrixTempPermissions[role.id] || new Set();
        updatedRolePermissions[role.id] = permissions.filter((p) =>
          permIds.has(Number(p.id)),
        );
      });

      setRolePermissions((prev) => ({
        ...prev,
        ...updatedRolePermissions,
      }));

      setIsEditingMatrix(false);
      setMatrixTempPermissions({});
      showToast("success", "All permissions updated successfully");
    } catch (error) {
      console.error("Error updating matrix permissions:", error);
      showToast("error", "Failed to update permissions");
      throw error;
    }
  };

  const handleCancelEditingMatrix = () => {
    setIsEditingMatrix(false);
    setMatrixTempPermissions({});
  };

  const matrixRoleHasPermission = (
    roleId: number,
    permissionId: number,
  ): boolean => {
    if (isEditingMatrix) {
      return matrixTempPermissions[roleId]?.has(permissionId) || false;
    }
    return roleHasPermission(roleId, permissionId);
  };
  /* ------------------------------------------------------------------------ */
  /*                 Permission Grouping / Helpers                            */
  /* ------------------------------------------------------------------------ */

  const groupPermissionsByResource = (): PermissionCategory[] => {
    // "Read Project" is implicit at the project level so it is hidden here.
    const visiblePermissions = permissions.filter(
      (perm) =>
        !(
          perm.resource?.toLowerCase() === "project" &&
          perm.action?.toLowerCase() === "read"
        ),
    );

    const grouped = visiblePermissions.reduce(
      (acc, perm) => {
        const resource = perm.resource || "Security Label";
        if (!acc[resource]) acc[resource] = [];
        acc[resource].push(perm);
        return acc;
      },
      {} as Record<string, PermissionResponseDto[]>,
    );

    return Object.entries(grouped).map(([resource, perms]) => ({
      id: resource.toLowerCase().replace(/\s+/g, "-"),
      label: resource,
      permissions: perms,
    }));
  };

  const permissionCategories = groupPermissionsByResource();
  const currentRole = roles.find((r) => r.id === selectedRoleId) || null;

  /* ------------------------------------------------------------------------ */
  /*                       Permissions Fetching (per role)                    */
  /* ------------------------------------------------------------------------ */

  const fetchRolePermissions = useCallback(
    async (roleId: number) => {
      if (rolePermissions[roleId]) return;
      if (!organization?.organizationId) return;

      setIsLoadingPermissions(true);
      try {
        const perms = await getPermissionsForRole(
          Number(organization.organizationId),
          projectId,
          roleId,
        );
        setRolePermissions((prev) => ({
          ...prev,
          [roleId]: perms,
        }));
      } catch (error) {
        console.error(`Error fetching permissions for role ${roleId}:`, error);
        showToast("error", "Failed to load role permissions");
      } finally {
        setIsLoadingPermissions(false);
      }
    },
    [organization?.organizationId, projectId, rolePermissions],
  );

  const fetchAllRolePermissions = useCallback(async () => {
    if (!organization?.organizationId) return;

    setIsLoadingPermissions(true);
    try {
      const orgId = Number(organization.organizationId);

      const promises = roles.map((role) =>
        getPermissionsForRole(orgId, projectId, role.id)
          .then((perms) => ({ roleId: role.id, perms }))
          .catch((error) => {
            console.error(
              `Error fetching permissions for role ${role.id}:`,
              error,
            );
            return { roleId: role.id, perms: [] as PermissionResponseDto[] };
          }),
      );

      const results = await Promise.all(promises);

      const newRolePermissions: Record<number, PermissionResponseDto[]> = {};
      results.forEach(({ roleId, perms }) => {
        newRolePermissions[roleId] = perms;
      });

      setRolePermissions(newRolePermissions);
      setInitialLoadComplete(true);
    } catch (error) {
      console.error("Error fetching all role permissions:", error);
      showToast("error", "Failed to load permissions");
    } finally {
      setIsLoadingPermissions(false);
    }
  }, [organization?.organizationId, projectId, roles]);

  /* ------------------------------------------------------------------------ */
  /*                               useEffect Hooks                            */
  /* ------------------------------------------------------------------------ */

  useEffect(() => {
    if (!initialLoadComplete && roles.length > 0) {
      fetchAllRolePermissions();
    }
  }, [roles, initialLoadComplete, fetchAllRolePermissions]);

  useEffect(() => {
    if (selectedRoleId && initialLoadComplete) {
      fetchRolePermissions(selectedRoleId);
    }
  }, [selectedRoleId, initialLoadComplete, fetchRolePermissions]);

  /* ------------------------------------------------------------------------ */
  /*                          Permission Check Helper                         */
  /* ------------------------------------------------------------------------ */

  const roleHasPermission = (roleId: number, permissionId: number): boolean =>
    rolePermissions[roleId]?.some((p) => p.id === permissionId) || false;

  const isOrganizationRole = (role: RoleResponseDto): boolean =>
    role.organizationId != null && role.projectId == null;

  const isProjectRole = (role: RoleResponseDto): boolean =>
    role.projectId != null && role.projectId === projectId;

  /* ------------------------------------------------------------------------ */
  /*                          Refetch Roles on Mount                          */
  /* ------------------------------------------------------------------------ */

  const refetchAllRoles = useCallback(async () => {
    if (!organization?.organizationId || !project?.projectId) return;

    try {
      const { items: updatedRoles } = await getAllRoles(
        organization.organizationId as number,
        project.projectId as number,
        true,
      );

      setRoles(updatedRoles);
    } catch (error) {
      console.error("Error refetching roles:", error);
      showToast("error", "Failed to reload roles");
    }
  }, [organization?.organizationId, project?.projectId]);

  // useEffect to refetch on mount
  useEffect(() => {
    refetchAllRoles();
  }, [refetchAllRoles]);

  /* ------------------------------------------------------------------------ */
  /*                                   Render                                 */
  /* ------------------------------------------------------------------------ */

  return (
    <div className="p-6 mx-auto">
      {/* Header */}
      <div className="mb-6 border-b border-base-300/50 pb-4">
        <div className="flex items-center justify-between mb-2">
          <h1 className="text-2xl font-bold">
            {t.translations.PROJECT_ROLES_AND_PERMISSIONS}
          </h1>
        </div>
        <p className="text-base-content/70">
          {t.translations.VIEW_PROJECT_LEVEL_ROLES_AND_PERMISSIONS}
        </p>
      </div>

      {/* Global lock notice (still useful context) */}
      {rolesLocked && (
        <div className="alert alert-warning mb-6">
          <LockClosedIcon className="w-6 h-6" />
          <div>
            <h3 className="font-bold">{t.translations.ROLES_LOCKED_BY_ORG}</h3>
            <div className="text-sm">
              {
                t.translations
                  .PROJECT_LEVEL_ROLE_CREATION_AND_PERMISSION_MODIFICATION_DESCRIPTION
              }
            </div>
          </div>
        </div>
      )}

      {/* Layout toggle */}
      <div className="mb-6">
        <label className="label">
          <span className="label-text font-medium">
            {t.translations.VIEW_LAYOUT}:
          </span>
        </label>
        <div className="btn-group">
          <button
            onClick={() => setActiveLayout("split-view")}
            className={`btn border-2 border-primary mr-3 ${
              activeLayout === "split-view" ? "btn-primary" : "btn-ghost"
            }`}
          >
            {t.translations.SPLIT_VIEW}
          </button>
          <button
            onClick={() => setActiveLayout("matrix")}
            className={`btn border-2 border-primary ${
              activeLayout === "matrix" ? "btn-primary" : "btn-ghost"
            }`}
          >
            {t.translations.MATRIX_VIEW}
          </button>
        </div>
      </div>

      {/* Layouts */}
      {activeLayout === "split-view" && (
        <SplitViewLayout
          roles={visibleRoles}
          activeTab={activeTab}
          onTabChange={handleTabChange}
          onUnarchiveClick={handleUnarchiveRole}
          rolesLocked={rolesLocked}
          selectedRoleId={selectedRoleId}
          permissionCategories={permissionCategories}
          currentRole={currentRole || null}
          isEditingPermissions={isEditingPermissions}
          isLoadingPermissions={isLoadingPermissions}
          tempPermissions={tempPermissions}
          onRoleSelection={handleRoleSelection}
          roleHasPermission={roleHasPermission}
          isOrganizationRole={isOrganizationRole}
          isProjectRole={isProjectRole}
          onEditClick={handleEditClick}
          onDeleteClick={handleDeleteClick}
          onCreateRole={() => setIsCreateModalOpen(true)}
          onStartEditingPermissions={handleStartEditingPermissions}
          onCancelEditingPermissions={handleCancelEditingPermissions}
          onSavePermissions={handleSavePermissions}
          onTogglePermission={handleTogglePermission}
        />
      )}

      {activeLayout === "matrix" && (
        <MatrixViewLayout
          roles={roles}
          rolesLocked={rolesLocked}
          permissionCategories={permissionCategories}
          isLoadingPermissions={isLoadingPermissions}
          initialLoadComplete={initialLoadComplete}
          tableContainerRef={tableContainerRef}
          isEditingMatrix={isEditingMatrix}
          onStartEditingMatrix={handleStartEditingMatrix}
          onCancelEditingMatrix={handleCancelEditingMatrix}
          onSaveMatrixPermissions={handleSaveMatrixPermissions}
          onToggleMatrixPermission={handleToggleMatrixPermission}
          roleHasPermission={matrixRoleHasPermission}
          isOrganizationRole={isOrganizationRole}
          isProjectRole={isProjectRole}
          onEditClick={handleEditClick}
        />
      )}

      {/* Modals */}
      <ProjectCreateRoleModal
        isOpen={isCreateModalOpen}
        onClose={() => setIsCreateModalOpen(false)}
        onSubmit={handleCreateRole}
        organizationId={organization?.organizationId || 0}
      />

      <ProjectEditRoleModal
        isOpen={isEditModalOpen}
        onClose={handleCloseEditModal}
        onSubmit={handleUpdateRole}
        role={roleToEdit}
      />

      <ProjectDeleteRoleModal
        isOpen={isDeleteModalOpen}
        onClose={handleCloseDeleteModal}
        onConfirm={handleDeleteRole}
        role={roleToDelete}
      />
    </div>
  );
};

export default ProjectRolesAndPermissions;
