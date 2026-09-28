// src/app/(home)/project_management/[id]/service_accounts/CreateServiceAccountView.tsx

import React, { useMemo } from "react";
import {
  ShieldExclamationIcon,
  MagnifyingGlassIcon,
} from "@heroicons/react/24/outline";
import { RoleResponseDto } from "@/app/(home)/types/responseDTOs";
import { useLanguage } from "@/app/contexts/Language";

/* -------------------------------------------------------------------------- */
/*                        Create Service Account View                         */
/* -------------------------------------------------------------------------- */

interface CreateServiceAccountViewProps {
  accountName: string;
  isProjectAdmin: boolean;
  selectedRoleId: string;
  roleSearchTerm: string;
  roles: RoleResponseDto[];
  rolesLoading: boolean;
  createLoading: boolean;

  onCancel: () => void;
  onCreate: () => void;
  onChangeAccountName: (value: string) => void;
  onToggleProjectAdmin: () => void;
  onChangeSelectedRole: (value: string) => void;
  onChangeRoleSearchTerm: (value: string) => void;
}

const CreateServiceAccountView: React.FC<CreateServiceAccountViewProps> = ({
  accountName,
  isProjectAdmin,
  selectedRoleId,
  roleSearchTerm,
  roles,
  rolesLoading,
  createLoading,
  onCancel,
  onCreate,
  onChangeAccountName,
  onToggleProjectAdmin,
  onChangeSelectedRole,
  onChangeRoleSearchTerm,
}) => {
  const { t } = useLanguage();

  const filteredRoles = useMemo(() => {
    const term = roleSearchTerm.trim().toLowerCase();
    if (!term) return roles;
    return roles.filter((role) => role.name.toLowerCase().includes(term));
  }, [roles, roleSearchTerm]);

  const createDisabled =
    !accountName.trim() ||
    (!isProjectAdmin && !selectedRoleId) ||
    createLoading;

  return (
    <div>
      <h2 className="text-2xl font-bold">
        {t.translations.CREATE_SERVICE_ACCOUNT}
      </h2>

      {/* Two-column layout: both columns stretch to match the taller one, */}
      {/* so toggling the role list on/off never changes this view's height. */}
      <div className="mt-4 grid grid-cols-1 md:grid-cols-2 gap-6 items-stretch">
        {/* Left column: Identity Details + Security Requirement */}
        <div className="flex flex-col gap-6 min-w-0">
          <div className="card bg-base-100 border border-base-300 flex-1">
            <div className="card-body">
              <h4 className="font-bold text-base">
                1. {t.translations.IDENTITY_DETAILS}
              </h4>

              <div className="form-control mt-2">
                <label className="label">
                  <span className="label-text font-semibold">
                    {t.translations.SERVICE_ACCOUNT_NAME}{" "}
                    <span className="text-error">*</span>
                  </span>
                </label>
                <input
                  type="text"
                  placeholder="sa-visualize"
                  className="input input-bordered"
                  value={accountName}
                  onChange={(e) => onChangeAccountName(e.target.value)}
                  disabled={createLoading}
                  autoFocus
                />
                <p className="label-text-alt text-base-content/60 mt-1 break-words">
                  {t.translations.SERVICE_ACCOUNT_NAME_HINT}
                </p>
              </div>
            </div>
          </div>

          <div className="alert alert-warning items-start">
            <ShieldExclamationIcon className="w-6 h-6 shrink-0" />
            <div>
              <h4 className="font-semibold">
                {t.translations.SECURITY_REQUIREMENT}
              </h4>
              <p className="text-sm">
                {t.translations.SECURITY_REQUIREMENT_DESCRIPTION}
              </p>
            </div>
          </div>
        </div>

        {/* Right column: Project Role Assignment */}
        <div className="card bg-base-100 border border-base-300 h-full min-w-0">
          <div className="card-body flex flex-col h-full">
            <h4 className="font-bold text-base">
              2. {t.translations.PROJECT_ROLE_ASSIGNMENT}
            </h4>

            <div className="form-control mt-2">
              <div className="flex w-full items-start gap-3 border border-base-300 rounded-lg p-3">
                <input
                  type="checkbox"
                  className="toggle toggle-sm toggle-primary mt-0.5 shrink-0"
                  checked={isProjectAdmin}
                  onChange={onToggleProjectAdmin}
                  disabled={createLoading}
                />
                <label className="flex-1 min-w-0 cursor-pointer">
                  <span className="font-semibold block">
                    {t.translations.PROJECT_ADMIN}
                  </span>
                  <span className="text-sm text-base-content/60 block mt-1 whitespace-normal break-words">
                    {t.translations.PROJECT_ADMIN_TOGGLE_DESCRIPTION}
                  </span>
                </label>
              </div>
            </div>

            {/* Fixed height (not min-h) so this section never grows past it — */}
            {/* the role list scrolls internally instead of pushing the card taller. */}
            <div className="h-[max(340px,40vh)] flex flex-col mt-4">
              {isProjectAdmin ? (
                <div className="flex-1 flex items-center justify-center text-center text-base-content/60 text-sm border border-dashed border-base-300 rounded-lg px-4">
                  {t.translations.PROJECT_ADMIN_GRANTS_FULL_ACCESS}
                </div>
              ) : (
                <>
                  <p className="text-sm text-base-content/60 mt-0 mb-3 leading-snug flex-none">
                    {t.translations.SELECT_ONE_ROLE_DESCRIPTION}
                  </p>
                  <div className="input input-bordered w-full mb-3 flex-none flex items-center gap-2">
                    <MagnifyingGlassIcon className="w-4 h-4 text-base-content/60 shrink-0" />
                    <input
                      type="text"
                      placeholder={t.translations.SEARCH_ROLES}
                      className="grow bg-transparent focus:outline-none"
                      value={roleSearchTerm}
                      onChange={(e) => onChangeRoleSearchTerm(e.target.value)}
                      disabled={createLoading}
                    />
                  </div>
                  {/* Negative margin + matching padding lets the scrollbar sit in that */}
                  {/* reclaimed space, so items keep the same width as the siblings above */}
                  {/* instead of shrinking to make room for it. */}
                  <div className="flex-1 min-h-0 overflow-y-auto -mr-1 pr-1 space-y-2">
                    {rolesLoading ? (
                      <div className="flex justify-center py-8">
                        <span className="loading loading-spinner loading-md" />
                      </div>
                    ) : filteredRoles.length === 0 ? (
                      <div className="text-center text-sm text-base-content/60 py-8">
                        {t.translations.NO_ROLES_MATCH_SEARCH}
                      </div>
                    ) : (
                      filteredRoles.map((role) => (
                        <label
                          key={role.id}
                          className={`flex items-start gap-3 p-3 border rounded-lg cursor-pointer ${
                            selectedRoleId === role.id.toString()
                              ? "border-primary"
                              : "border-base-300"
                          }`}
                        >
                          <input
                            type="radio"
                            name="service-account-role"
                            className="radio radio-sm mt-0.5"
                            checked={selectedRoleId === role.id.toString()}
                            onChange={() =>
                              onChangeSelectedRole(role.id.toString())
                            }
                            disabled={createLoading}
                          />
                          <span className="flex-1 min-w-0">
                            <span className="font-semibold text-sm block">
                              {role.name}
                            </span>
                            {role.description && (
                              <span className="text-sm text-base-content/60 block mt-0.5 break-words">
                                {role.description}
                              </span>
                            )}
                          </span>
                        </label>
                      ))
                    )}
                  </div>
                </>
              )}
            </div>
          </div>
        </div>
      </div>

      {/* Actions */}
      <div className="mt-6 flex justify-start gap-3">
        <button
          className="btn btn-ghost"
          onClick={onCancel}
          disabled={createLoading}
        >
          {t.translations.CANCEL}
        </button>
        <button
          className={`btn btn-primary gap-2 ${
            createDisabled ? "btn-disabled" : ""
          }`}
          disabled={createDisabled}
          onClick={onCreate}
        >
          {createLoading && (
            <span className="loading loading-spinner loading-sm" />
          )}
          {t.translations.GENERATE_CREDENTIALS}
        </button>
      </div>
    </div>
  );
};

export default CreateServiceAccountView;
