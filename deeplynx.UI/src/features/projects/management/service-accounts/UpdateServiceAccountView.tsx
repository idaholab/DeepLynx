
import React, { useMemo } from "react";
import {
  ShieldExclamationIcon,
  MagnifyingGlassIcon,
  PlusIcon,
  TrashIcon,
} from "@heroicons/react/24/outline";
import { RoleResponseDto } from "@/shared/types/responseDTOs";
import { useLanguage } from "@/core/providers/Language";

interface UpdateServiceAccountViewProps {
  accountName: string;
  isProjectAdmin: boolean;
  selectedRoleId: string;
  roleSearchTerm: string;
  roles: RoleResponseDto[];
  rolesLoading: boolean;
  saveLoading: boolean;

  apiKeys: string[];
  apiKeysLoading: boolean;
  generateKeyLoading: boolean;
  deleteKeyLoading: string | null; // key currently being deleted, if any

  deleteAccountLoading: boolean;

  onCancel: () => void;
  onSave: () => void;
  onChangeAccountName: (value: string) => void;
  onToggleProjectAdmin: () => void;
  onChangeSelectedRole: (value: string) => void;
  onChangeRoleSearchTerm: (value: string) => void;
  onGenerateNewKey: () => void;
  onDeleteKey: (key: string) => void;
  onDeleteServiceAccount: () => void;
}

const UpdateServiceAccountView: React.FC<UpdateServiceAccountViewProps> = ({
  accountName,
  isProjectAdmin,
  selectedRoleId,
  roleSearchTerm,
  roles,
  rolesLoading,
  saveLoading,
  apiKeys,
  apiKeysLoading,
  generateKeyLoading,
  deleteKeyLoading,
  deleteAccountLoading,
  onCancel,
  onSave,
  onChangeAccountName,
  onToggleProjectAdmin,
  onChangeSelectedRole,
  onChangeRoleSearchTerm,
  onGenerateNewKey,
  onDeleteKey,
  onDeleteServiceAccount,
}) => {
  const { t } = useLanguage();

  const filteredRoles = useMemo(() => {
    const term = roleSearchTerm.trim().toLowerCase();
    if (!term) return roles;
    return roles.filter((role) => role.name.toLowerCase().includes(term));
  }, [roles, roleSearchTerm]);

  const trimmedName = accountName.trim();
  const nameTooLong = trimmedName.length > 255;
  const nameEmpty = trimmedName.length === 0;

  const saveDisabled =
    nameEmpty ||
    nameTooLong ||
    (!isProjectAdmin && !selectedRoleId) ||
    saveLoading;

  return (
    <div>
      <h2 className="text-2xl font-bold">
        {t.translations.EDIT_SERVICE_ACCOUNT}
      </h2>

      <div className="mt-4 grid grid-cols-1 md:grid-cols-2 gap-6 items-stretch">
        <div className="flex flex-col gap-6 min-w-0">
          <div className="card bg-base-100 border border-base-300 flex-1">
            <div className="card-body">
              <h4 className="font-bold text-base">
                1. {t.translations.IDENTITY_DETAILS}
              </h4>

              <div className="form-control mt-2">
                <label className="label mb-1">
                  <span className="label-text font-semibold">
                    {t.translations.SERVICE_ACCOUNT_NAME}{" "}
                    <span className="text-error mr-2">*</span>
                  </span>
                </label>
                <input
                  type="text"
                  placeholder="sa-visualize"
                  className="input input-bordered"
                  value={accountName}
                  onChange={(e) => onChangeAccountName(e.target.value)}
                  disabled={saveLoading}
                  maxLength={255}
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

        {/* Right column: Project Role Assignment (identical to create) */}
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
                  disabled={saveLoading}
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
                      disabled={saveLoading}
                    />
                  </div>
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
                            disabled={saveLoading}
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

      {/* API Keys */}
      <div className="card bg-base-100 border border-base-300 mt-6">
        <div className="card-body">
          <div className="flex items-center justify-between">
            <h4 className="font-bold text-base">
              {t.translations.API_KEYPAIRS}
            </h4>
            <button
              className="btn btn-primary btn-sm gap-2"
              onClick={onGenerateNewKey}
              disabled={generateKeyLoading}
            >
              {generateKeyLoading && (
                <span className="loading loading-spinner loading-xs" />
              )}
              <PlusIcon className="w-4 h-4" />
              {t.translations.GENERATE_NEW}
            </button>
          </div>

          <div className="mt-4 space-y-2">
            {apiKeysLoading ? (
              <div className="flex justify-center py-6">
                <span className="loading loading-spinner loading-md" />
              </div>
            ) : apiKeys.length === 0 ? (
              <div className="text-center text-sm text-base-content/60 py-6">
                {t.translations.NO_API_KEYS_CONFIGURED}
              </div>
            ) : (
              apiKeys.map((key, index) => (
                <div
                  key={key}
                  className="flex items-center gap-3 bg-base-200 rounded-lg px-4 py-3"
                >
                  <span className="badge badge-neutral badge-sm shrink-0">
                    {index + 1}
                  </span>
                  <span className="font-mono text-sm truncate flex-1" title={key}>
                    {key}
                  </span>
                  <button
                    className="btn btn-ghost btn-xs text-error shrink-0"
                    onClick={() => onDeleteKey(key)}
                    disabled={deleteKeyLoading === key}
                    aria-label={t.translations.DELETE}
                  >
                    {deleteKeyLoading === key ? (
                      <span className="loading loading-spinner loading-xs" />
                    ) : (
                      <TrashIcon className="w-4 h-4" />
                    )}
                  </button>
                </div>
              ))
            )}
          </div>
        </div>
      </div>

      {/* Danger zone */}
      <div className="card bg-base-100 border border-error/40 mt-6">
        <div className="card-body">
          <div className="mt-2 flex items-center justify-between gap-4 flex-wrap">
            <p className="text-sm text-base-content/60">
              {t.translations.DELETE_SERVICE_ACCOUNT_WARNING}
            </p>
            <button
              className="btn btn-error btn-sm gap-2"
              onClick={onDeleteServiceAccount}
              disabled={deleteAccountLoading}
            >
              {deleteAccountLoading && (
                <span className="loading loading-spinner loading-xs" />
              )}
              {t.translations.DELETE_SERVICE_ACCOUNT}
            </button>
          </div>
        </div>
      </div>

      {/* Actions */}
      <div className="mt-6 flex justify-start gap-3">
        <button
          className="btn btn-ghost"
          onClick={onCancel}
          disabled={saveLoading}
        >
          {t.translations.CANCEL}
        </button>
        <button
          className={`btn btn-primary gap-2 ${saveDisabled ? "btn-disabled" : ""}`}
          disabled={saveDisabled}
          onClick={onSave}
        >
          {saveLoading && <span className="loading loading-spinner loading-sm" />}
          {t.translations.SAVE_CHANGES}
        </button>
      </div>
    </div>
  );
};

export default UpdateServiceAccountView;