// src/features/projects/management/service-accounts/ProjectServiceAccountsTable.tsx

"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import toast from "react-hot-toast";

import { useLanguage } from "@/core/providers/Language";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { useLocalPagination } from "@/shared/hooks/useLocalPagination";
import PaginationControls from "@/shared/components/PaginationControls";
import ToastInfoModal from "@/shared/components/ToastInfoModal";
import {
  ProjectResponseDto,
  ProjectMemberResponseDto,
  UserResponseDto,
  RoleResponseDto,
} from "@/shared/types/responseDTOs";
import { getAllUsers } from "@/shared/api/userServices";
import { getAllRoles } from "@/shared/api/roleServices";
import { addServiceAccountToProject, 
  getProjectMembers, 
  updateServiceAccount, 
  deleteServiceAccount 
} from "@/shared/api/projectsServices";
import { 
  createServiceAccountApiKey,
  getServiceAccountApiKeys,
  deleteServiceAccountApiKey
 } from "@/features/settings/api/settingsServices";
import CreateServiceAccountView from "./CreateServiceAccountView";
import UpdateServiceAccountView from "./UpdateServiceAccountView";
import DeleteServiceAccountModal from "./DeleteServiceAccountModal";

type ServiceAccountsView = "list" | "create" | "update";

/* -------------------------------------------------------------------------- */
/*                                   Types                                    */
/* -------------------------------------------------------------------------- */

interface Props {
  project: ProjectResponseDto | null;
}

interface ServiceAccountRow extends UserResponseDto {
  isProjectAdmin: boolean;
}

/* -------------------------------------------------------------------------- */
/*                        ProjectServiceAccountsTable                        */
/* -------------------------------------------------------------------------- */

const ProjectServiceAccountsTable = ({ project }: Props) => {
  const { t } = useLanguage();
  const { organization } = useOrganizationSession();

  const organizationId = organization?.organizationId
    ? Number(organization.organizationId)
    : undefined;
  const projectId = project?.id ? Number(project.id) : undefined;

  const [rawServiceAccounts, setRawServiceAccounts] = useState<UserResponseDto[]>([]);
  const [projectMembers, setProjectMembers] = useState<ProjectMemberResponseDto[]>([]);
  const [loading, setLoading] = useState(false);

  const [searchTerm, setSearchTerm] = useState("");

  /* ---------------------------- Create View State --------------------------- */

  const [view, setView] = useState<ServiceAccountsView>("list");
  const [newAccountName, setNewAccountName] = useState("");
  const [isProjectAdmin, setIsProjectAdmin] = useState(false);
  const [selectedRoleId, setSelectedRoleId] = useState("");
  const [roleSearchTerm, setRoleSearchTerm] = useState("");
  const [projectRoles, setProjectRoles] = useState<RoleResponseDto[]>([]);
  const [rolesLoading, setRolesLoading] = useState(false);
  const [createLoading, setCreateLoading] = useState(false);
  
  const [selectedAccount, setSelectedAccount] = useState<ServiceAccountRow | null>(null);
  const [editAccountName, setEditAccountName] = useState("");
  const [editIsProjectAdmin, setEditIsProjectAdmin] = useState(false);
  const [editSelectedRoleId, setEditSelectedRoleId] = useState("");
  const [editRoleSearchTerm, setEditRoleSearchTerm] = useState("");
  const [saveLoading, setSaveLoading] = useState(false);
  const [deleteAccountLoading, setDeleteAccountLoading] = useState(false);
  const [deleteAccountModal, setDeleteAccountModal] = useState<{
    isOpen: boolean;
    accountName: string;
  }>({ isOpen: false, accountName: "" });

  const [apiKeys, setApiKeys] = useState<string[]>([]);
  const [apiKeysLoading, setApiKeysLoading] = useState(false);
  const [generateKeyLoading, setGenerateKeyLoading] = useState(false);
  const [deleteKeyLoading, setDeleteKeyLoading] = useState<string | null>(null);

  const resetCreateViewState = () => {
    setNewAccountName("");
    setIsProjectAdmin(false);
    setSelectedRoleId("");
    setRoleSearchTerm("");
  };

  const openCreateView = async () => {
    setView("create");

    if (!organizationId || !projectId) return;

    setRolesLoading(true);
    try {
      const { items } = await getAllRoles(organizationId, projectId);
      setProjectRoles(items);
    } catch (error) {
      console.error("Failed to load project roles:", error);
      toast.error(t.translations.UNABLE_TO_LOAD_SERVICE_ACCOUNTS);
    } finally {
      setRolesLoading(false);
    }
  };

  const cancelCreateView = () => {
    setView("list");
    resetCreateViewState();
  };

  const handleToggleProjectAdmin = () => {
    setIsProjectAdmin((prev) => !prev);
    setSelectedRoleId("");
  };

  const loadServiceAccounts = useCallback(async () => {
    if (!organizationId || !projectId) return;

    setLoading(true);
    try {
      const [{ items }, { items: members }] = await Promise.all([
        getAllUsers(organizationId, projectId, false, true, false),
        getProjectMembers(organizationId, projectId),
      ]);

      const onlyServiceAccounts = items.filter(
        (u) => (u as UserResponseDto & { accountType?: string }).accountType === "service",
      );

      setRawServiceAccounts(onlyServiceAccounts);
      setProjectMembers(members);
    } catch (error) {
      console.error("Failed to load service accounts:", error);
      toast.error(t.translations.UNABLE_TO_LOAD_SERVICE_ACCOUNTS);
    } finally {
      setLoading(false);
    }
  }, [organizationId, projectId, t]);

  const handleCreateServiceAccount = async () => {
    if (!organizationId || !projectId) return;

    setCreateLoading(true);
    try {
      const serviceAccount = await addServiceAccountToProject(
        organizationId,
        projectId,
        newAccountName.trim(),
        isProjectAdmin ? undefined : Number(selectedRoleId),
        isProjectAdmin,
      );

      const { apiKey, apiSecret } = await createServiceAccountApiKey(
        organizationId,
        projectId,
        serviceAccount.id,
      );

      setView("list");
      resetCreateViewState();
      await loadServiceAccounts();

      toast.success(
        (toastInstance) => (
          <ToastInfoModal
            title={t.translations.SERVICE_ACCOUNT_CREATED_SUCCESS}
            toastId={toastInstance.id}
            infoDisplay={[`Key: ${apiKey}`, `Secret: ${apiSecret}`]}
          />
        ),
        { duration: Infinity, style: { maxWidth: "none" } },
      );
    } catch (error) {
      console.error("Failed to create service account:", error);
      toast.error(t.translations.SERVICE_ACCOUNT_CREATION_FAILED);
    } finally {
      setCreateLoading(false);
    }
  };

  const openUpdateView = async (account: ServiceAccountRow) => {
    setSelectedAccount(account);
    setEditAccountName(account.name);
    setEditIsProjectAdmin(account.isProjectAdmin);
    setEditRoleSearchTerm("");
    setView("update");

    if (!organizationId || !projectId) return;

    setRolesLoading(true);
    setApiKeysLoading(true);
    try {
      const [{ items }, keys] = await Promise.all([
        getAllRoles(organizationId, projectId),
        getServiceAccountApiKeys(organizationId, projectId, account.id),
      ]);
      setProjectRoles(items);

      // ASSUMPTION: ProjectMemberResponseDto only exposes the role's name, not
      // its id, so the account's current role is matched by name against the
      // freshly-loaded role list. Breaks if two roles in the project share a
      // name — ideally the backend exposes roleId directly on the member DTO.
      const matchedRole = items.find((r) => r.name === account.role);
      setEditSelectedRoleId(matchedRole ? matchedRole.id.toString() : "");
      setApiKeys(keys);
    } catch (error) {
      console.error("Failed to load data for service account update:", error);
      toast.error(t.translations.UNABLE_TO_LOAD_SERVICE_ACCOUNTS);
    } finally {
      setRolesLoading(false);
      setApiKeysLoading(false);
    }
  };

  const cancelUpdateView = () => {
    setView("list");
    setSelectedAccount(null);
  };

  const handleToggleEditProjectAdmin = () => {
    setEditIsProjectAdmin((prev) => !prev);
    setEditSelectedRoleId("");
  };

  const handleSaveServiceAccount = async () => {
    if (!organizationId || !projectId || !selectedAccount) return;

    setSaveLoading(true);
    try {
      await updateServiceAccount(organizationId, projectId, selectedAccount.id, {
        name: editAccountName.trim(),
        roleId: editIsProjectAdmin ? undefined : Number(editSelectedRoleId),
        isProjectAdmin: editIsProjectAdmin,
      });

      setView("list");
      setSelectedAccount(null);
      await loadServiceAccounts();
      toast.success(t.translations.SERVICE_ACCOUNT_UPDATED_SUCCESS);
    } catch (error) {
      console.error("Failed to update service account:", error);
      toast.error(t.translations.SERVICE_ACCOUNT_UPDATE_FAILED);
    } finally {
      setSaveLoading(false);
    }
  };

  const handleGenerateNewKey = async () => {
    if (!organizationId || !projectId || !selectedAccount) return;

    setGenerateKeyLoading(true);
    try {
      const { apiKey, apiSecret } = await createServiceAccountApiKey(
        organizationId,
        projectId,
        selectedAccount.id,
      );

      toast.success(
        (toastInstance) => (
          <ToastInfoModal
            title={t.translations.API_KEYPAIR_CREATED_SUCCESS}
            toastId={toastInstance.id}
            infoDisplay={[`Key: ${apiKey}`, `Secret: ${apiSecret}`]}
          />
        ),
        { duration: Infinity, style: { maxWidth: "none" } },
      );

      const keys = await getServiceAccountApiKeys(organizationId, projectId, selectedAccount.id);
      setApiKeys(keys);
    } catch (error) {
      console.error("Failed to generate new API key:", error);
      toast.error(t.translations.API_KEYPAIR_CREATION_FAILED);
    } finally {
      setGenerateKeyLoading(false);
    }
  };

  const handleDeleteKey = async (key: string) => {
    if (!organizationId || !projectId || !selectedAccount) return;

    setDeleteKeyLoading(key);
    try {
      await deleteServiceAccountApiKey(organizationId, projectId, selectedAccount.id, key);
      setApiKeys((prev) => prev.filter((k) => k !== key));
      toast.success(t.translations.API_KEYPAIR_DELETED_SUCCESS);
    } catch (error) {
      console.error("Failed to delete API key:", error);
      toast.error(t.translations.API_KEYPAIR_DELETION_FAILED);
    } finally {
      setDeleteKeyLoading(null);
    }
  };
  
  const openDeleteServiceAccountModal = () => {
    if (!selectedAccount) return;
    setDeleteAccountModal({ isOpen: true, accountName: selectedAccount.name });
  };

  const cancelDeleteServiceAccountModal = () => {
    setDeleteAccountModal({ isOpen: false, accountName: "" });
  };

  const confirmDeleteServiceAccount = async () => {
    if (!organizationId || !projectId || !selectedAccount) return;

    setDeleteAccountLoading(true);
    try {
      await deleteServiceAccount(organizationId, projectId, selectedAccount.id);
      setDeleteAccountModal({ isOpen: false, accountName: "" });
      setView("list");
      setSelectedAccount(null);
      await loadServiceAccounts();
      toast.success(t.translations.SERVICE_ACCOUNT_DELETED_SUCCESS);
    } catch (error) {
      console.error("Failed to delete service account:", error);
      toast.error(t.translations.SERVICE_ACCOUNT_DELETE_FAILED);
    } finally {
      setDeleteAccountLoading(false);
    }
  };

  useEffect(() => {
    loadServiceAccounts();
  }, [loadServiceAccounts]);

  /* ------------------- Join service accounts <-> members ------------------- */
  const serviceAccounts: ServiceAccountRow[] = useMemo(() => {
    const memberById = new Map(
      projectMembers
        .filter((m) => m.type === "user" && m.memberId != null)
        .map((m) => [m.memberId as number, m]),
    );

    return rawServiceAccounts.map((account) => {
      const member = memberById.get(account.id);
      return {
        ...account,
        role: member?.role ?? undefined,
        isProjectAdmin: member?.isProjectAdmin ?? false,
      };
    });
  }, [rawServiceAccounts, projectMembers]);

  /* -------------------------------- Search --------------------------------- */

  const filteredAccounts = useMemo(() => {
    const term = searchTerm.trim().toLowerCase();
    const accounts = term
      ? serviceAccounts.filter((account) =>
          account.name.toLowerCase().includes(term),
        )
      : serviceAccounts;

    return [...accounts].sort((a, b) => a.name.localeCompare(b.name));
  }, [serviceAccounts, searchTerm]);

  /* ------------------------------ Pagination ------------------------------ */

  const {
    currentPage,
    pageSize,
    paginatedItems,
    resetPagination,
    setCurrentPage,
    setPageSize,
    totalPages,
  } = useLocalPagination({
    items: filteredAccounts,
    initialPageSize: 10,
  });

  useEffect(() => {
    resetPagination();
  }, [filteredAccounts, resetPagination]);

  /* --------------------------------- Render -------------------------------- */

  return (
    <div className="p-6">
      <div className="card bg-base-100 border border-primary">
        <div className="card-body">
          {view === "create" ? (
            <CreateServiceAccountView
              accountName={newAccountName}
              isProjectAdmin={isProjectAdmin}
              selectedRoleId={selectedRoleId}
              roleSearchTerm={roleSearchTerm}
              roles={projectRoles}
              rolesLoading={rolesLoading}
              createLoading={createLoading}
              onCancel={cancelCreateView}
              onCreate={handleCreateServiceAccount}
              onChangeAccountName={setNewAccountName}
              onToggleProjectAdmin={handleToggleProjectAdmin}
              onChangeSelectedRole={setSelectedRoleId}
              onChangeRoleSearchTerm={setRoleSearchTerm}
            />
          ) : view === "update" && selectedAccount ? (
            <UpdateServiceAccountView
              accountName={editAccountName}
              isProjectAdmin={editIsProjectAdmin}
              selectedRoleId={editSelectedRoleId}
              roleSearchTerm={editRoleSearchTerm}
              roles={projectRoles}
              rolesLoading={rolesLoading}
              saveLoading={saveLoading}
              apiKeys={apiKeys}
              apiKeysLoading={apiKeysLoading}
              generateKeyLoading={generateKeyLoading}
              deleteKeyLoading={deleteKeyLoading}
              deleteAccountLoading={deleteAccountLoading}
              onCancel={cancelUpdateView}
              onSave={handleSaveServiceAccount}
              onChangeAccountName={setEditAccountName}
              onToggleProjectAdmin={handleToggleEditProjectAdmin}
              onChangeSelectedRole={setEditSelectedRoleId}
              onChangeRoleSearchTerm={setEditRoleSearchTerm}
              onGenerateNewKey={handleGenerateNewKey}
              onDeleteKey={handleDeleteKey}
              onDeleteServiceAccount={openDeleteServiceAccountModal}
            />
          ) : (
            <>
              <h2 className="text-2xl font-bold">
                {t.translations.SERVICE_ACCOUNTS}
              </h2>

              {/* Header */}
              <div className="mt-4 flex flex-col gap-3 border-b border-base-300/50 pb-4 sm:flex-row sm:items-center sm:justify-between">
                <input
                  type="text"
                  placeholder="Search service accounts..."
                  className="input input-bordered input-sm w-full sm:max-w-xs"
                  value={searchTerm}
                  onChange={(e) => setSearchTerm(e.target.value)}
                />

                <button
                  className="btn btn-primary btn-sm sm:btn-md"
                  onClick={openCreateView}
                >
                  {t.translations.ADD_SERVICE_ACCOUNT}
                </button>
              </div>

              {/* Table */}
              <div className="mt-4 overflow-x-auto">
                <table className="table">
                  <thead>
                    <tr>
                      <th>{t.translations.SERVICE_ACCOUNTS}</th>
                      <th>{t.translations.ASSIGNED_PROJECT_ROLES}</th>
                      <th className="text-right">{t.translations.ACTIONS}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {loading ? (
                      <tr>
                        <td colSpan={4} className="py-8 text-center">
                          <span className="loading loading-spinner loading-md" />
                        </td>
                      </tr>
                    ) : paginatedItems.length === 0 ? (
                      <tr>
                        <td colSpan={4} className="py-8 text-center text-base-content/60">
                          {t.translations.NO_SERVICE_ACCOUNTS_FOUND}
                        </td>
                      </tr>
                    ) : (
                      paginatedItems.map((account) => (
                        <tr key={account.id}>
                          <td>
                            <span className="inline-flex items-center gap-1.5">
                              <span className="font-semibold">{account.name}</span>
                              {account.isProjectAdmin && (
                                <span className="badge badge-sm badge-warning">
                                  {t.translations.ADMIN}
                                </span>
                              )}
                            </span>
                          </td>
                          <td>
                            {account.role ? (
                              <span className="badge badge-outline badge-sm">
                                {account.role}
                              </span>
                            ) : (
                              <span className="text-sm text-base-content/50">—</span>
                            )}
                          </td>
                          <td className="text-right">
                            <button
                              className="btn btn-outline btn-xs sm:btn-sm"
                              onClick={() => openUpdateView(account)}
                            >
                              {t.translations.MANAGE}
                            </button>
                          </td>
                        </tr>
                      ))
                    )}
                  </tbody>
                </table>
              </div>

              {/* Pagination */}
              <div className="mt-2 flex justify-end">
                <PaginationControls
                  currentPage={currentPage}
                  pageSize={pageSize}
                  totalPages={totalPages}
                  onPageChange={setCurrentPage}
                  onPageSizeChange={setPageSize}
                />
              </div>
            </>
          )}
        </div>
      </div>
      <DeleteServiceAccountModal
        confirmModal={deleteAccountModal}
        loading={deleteAccountLoading}
        onCancel={cancelDeleteServiceAccountModal}
        onConfirm={confirmDeleteServiceAccount}
      />
    </div>
  );
};

export default ProjectServiceAccountsTable;