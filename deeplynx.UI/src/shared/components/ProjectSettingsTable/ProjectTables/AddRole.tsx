"use client";

import React from "react";
import { useLanguage } from "@/core/providers/Language";
import { CreateRoleRequestDto, PermissionRequestDto } from "@/shared/types/requestDTOs";
interface AddRoleProps {
  role: CreateRoleRequestDto;
  setRole: (role: CreateRoleRequestDto) => void;
  permissions: PermissionRequestDto[];
  setPermissions: (permissions: PermissionRequestDto[]) => void;
  onCancel: () => void;
  onSave: () => void;
}

const AddRole: React.FC<AddRoleProps> = ({
  role,
  setRole,
  permissions,
  setPermissions,
  onCancel,
  onSave
}) => {
  const { t } = useLanguage();

  const handleRoleChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const { name, value } = e.target;
    setRole({ ...role, [name]: value });
  };

  return (
    <div>
      <h2 className="card-title">{t.translations.ROLE_DETAILS}</h2>
      <form method="dialog" className="flex flex-col gap-4 w-full mt-6">
        <input
          type="text"
          name="name"
          placeholder={role.name || 'Role name'}
          className="input input-primary w-full"
          value={role.name || ''}
          onChange={handleRoleChange}
        />
        <input
          type="text"
          name="description"
          placeholder={role.description || 'Description'}
          className="input input-primary w-full"
          value={role.description || ''}
          onChange={handleRoleChange}
        />
        <div className="mt-6">
          <h2 className="card-title">{t.translations.ROLE_PERMISSIONS}</h2>
          {/* Add back in with permissions */}
          {/* <RoleManagementTable
            projectData={permissions.filter(p => p.resource === 'project')}
            userData={permissions.filter(p => p.resource === 'user')}
          /> */}
        </div>
        <div className="modal-action">
          <button className="btn" onClick={onCancel}>
            {t.translations.CANCEL}
          </button>
          <button className="btn btn-primary" onClick={onSave}>
            {t.translations.SAVE}
          </button>
        </div>
      </form>
    </div>
  );
};

export default AddRole;