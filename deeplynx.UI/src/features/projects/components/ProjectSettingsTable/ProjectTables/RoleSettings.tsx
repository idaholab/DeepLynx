import React, { useState, useEffect } from "react";
import { useLanguage } from "@/core/providers/Language";
import RoleDetails from "./RoleDetails";
import { useRouter, useSearchParams } from "next/navigation";
import {
  getAllRoles,
  updateRole,
} from "@/shared/api/roleServices";
import {
  RoleResponseDto,
  PermissionResponseDto,
} from "@/shared/types/responseDTOs";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import { paths } from "@/core/router/paths";
import { UpdateRoleRequestDto } from "@/shared/types/requestDTOs";

interface RoleSettingsProps {
  id?: string | string[];
}

const RoleSettings = ({ id }: RoleSettingsProps) => {
  const router = useRouter();
  const searchParams = useSearchParams();

  const [role, setRole] = useState<RoleResponseDto | null>(null);
  const [permissions, setPermissions] = useState<PermissionResponseDto[]>([]);
  const { organization } = useOrganizationSession();
  const { project } = useProjectSession();

  // Fetch role and permissions data on component mount
  useEffect(() => {
    const roleId = searchParams.get("roleId");
    if (roleId && organization?.organizationId && project?.projectId) {
      getAllRoles(
        organization?.organizationId as number,
        project?.projectId as number
      )
        .then(({ items }) => {
          setRole(
            items.find((r: RoleResponseDto) => r.id === Number(roleId)) || null
          );
          // Add API call to get permissions based on roleId
        })
        .catch((error) => {
          console.error("Error fetching role data:", error);
        });
    }
  }, [searchParams, organization?.organizationId, project?.projectId]);

  const onCancel = () => {
    router.push(
      `${paths.projectSettings({ orgId: organization?.organizationId ?? "", projectId: String(id ?? "") })}?tab=Roles`
    );
  };

  //Function for saving roles and permissions
  const onSave = async () => {
    if (role) {
      try {
        const dto: UpdateRoleRequestDto = {
          name: role.name,
          description: role.description!,
        };
        await updateRole(
          organization?.organizationId as number,
          project?.projectId as number,
          role.id,
          dto
        );
        const { items: updatedRoles } = await getAllRoles(
          organization?.organizationId as number,
          project?.projectId as number
        );
        setRole(
          updatedRoles.find(
            (updatedRole: { id: number }) => updatedRole.id === role.id
          ) || null
        );
        router.push(
          `${paths.projectSettings({ orgId: organization?.organizationId ?? "", projectId: String(id ?? "") })}?tab=Roles`
        );
      } catch (error) {
        console.error("Error updating role:", error);
      }
    }
  };

  return (
    <div className="bg-base-100 text-accent-content rounded-xl p-0 shadow-md card">
      <div className="card-body">
        <div className="w-full">
          {role && (
            <RoleDetails
              role={role}
              setRole={setRole}
              permissions={permissions}
              setPermissions={setPermissions}
              onCancel={onCancel}
              onSave={onSave}
            />
          )}
        </div>
      </div>
    </div>
  );
};

export default RoleSettings;
