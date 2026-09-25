// src/app/(home)/project_management/[id]/service_accounts/ProjectServiceAccountsTable.tsx

"use client";

import { useEffect, useMemo, useState } from "react";
import { useRouter } from "next/navigation";
import toast from "react-hot-toast";

import { useLanguage } from "@/app/contexts/Language";
import { useOrganizationSession } from "@/app/contexts/OrganizationSessionProvider";
import { useLocalPagination } from "@/app/hooks/useLocalPagination";
import PaginationControls from "@/app/(home)/components/PaginationControls";
import {
  ProjectResponseDto,
  ProjectMemberResponseDto,
  UserResponseDto,
} from "@/app/(home)/types/responseDTOs";

// Reuses the existing paginated users endpoint (UserBusiness.GetAllUsersPaginated)
// with includeServiceAccounts=true, then we filter to accountType === "service"
// on this side. No new backend endpoint required.
import { getAllUsers } from "@/app/lib/client_service/user_services.client";

/* -------------------------------------------------------------------------- */
/*                                   Types                                    */
/* -------------------------------------------------------------------------- */

interface Props {
  project: ProjectResponseDto | null;
  // Passed down from ProjectManagementClient, which already fetches this for
  // ProjectUsersTable — service accounts are ProjectMembers too (Type: "user"),
  // so we join on MemberId here instead of firing a second members request.
  projectMembers: ProjectMemberResponseDto[];
}

type StatusFilter = "all" | "active" | "inactive";

interface ServiceAccountRow extends UserResponseDto {
  isProjectAdmin: boolean;
}

/* -------------------------------------------------------------------------- */
/*                                  Helpers                                   */
/* -------------------------------------------------------------------------- */

const isActive = (row: UserResponseDto): boolean => row.isActive && !row.isArchived;

const formatRelativeLastUsed = (value: string | Date | null | undefined): string => {
  if (!value) return "Never";
  const date = typeof value === "string" ? new Date(value) : value;
  if (Number.isNaN(date.getTime())) return "Never";

  const diffMs = Date.now() - date.getTime();
  const diffMins = Math.floor(diffMs / 60000);
  const diffHours = Math.floor(diffMins / 60);
  const diffDays = Math.floor(diffHours / 24);

  if (diffMins < 1) return "Just now";
  if (diffMins < 60) return `${diffMins} min${diffMins === 1 ? "" : "s"} ago`;
  if (diffHours < 24) return `${diffHours} hour${diffHours === 1 ? "" : "s"} ago`;
  return `${diffDays} day${diffDays === 1 ? "" : "s"} ago`;
};

/* -------------------------------------------------------------------------- */
/*                        ProjectServiceAccountsTable                        */
/* -------------------------------------------------------------------------- */

const ProjectServiceAccountsTable = ({ project, projectMembers }: Props) => {
  const { t } = useLanguage();
  const router = useRouter();
  const { organization } = useOrganizationSession();

  const organizationId = organization?.organizationId
    ? Number(organization.organizationId)
    : undefined;
  const projectId = project?.id ? Number(project.id) : undefined;

  const [rawServiceAccounts, setRawServiceAccounts] = useState<UserResponseDto[]>([]);
  const [loading, setLoading] = useState(false);

  const [searchTerm, setSearchTerm] = useState("");
  const [statusFilter, setStatusFilter] = useState<StatusFilter>("active");

  /* ---------------------------- Load on mount ---------------------------- */

  useEffect(() => {
    if (!organizationId || !projectId) return;

    let cancelled = false;

    const loadServiceAccounts = async () => {
      setLoading(true);
      try {
        // getAllUsers(organizationId, projectId, includeArchived, includeServiceAccounts,
        // includeTestAccounts, pageNumber, pageSize) — pageSize defaults to -1 (all results).
        const { items } = await getAllUsers(
          organizationId,
          projectId,
          false, // includeArchived
          true, // includeServiceAccounts
          false, // includeTestAccounts
        );

        // accountType is present on the wire ("standard" | "service", lowercase)
        // even though it's missing from the current UserResponseDto type in
        // responseDTOs.ts. Add it there: accountType: "standard" | "service" | "test";
        // Cast locally until that type is updated.
        const onlyServiceAccounts = items.filter(
          (u) => (u as UserResponseDto & { accountType?: string }).accountType === "service",
        );

        if (!cancelled) setRawServiceAccounts(onlyServiceAccounts);
      } catch (error) {
        console.error("Failed to load service accounts:", error);
        if (!cancelled) {
          toast.error(
            t.translations.UNABLE_TO_LOAD_SERVICE_ACCOUNTS ??
              "Unable to load service accounts",
          );
        }
      } finally {
        if (!cancelled) setLoading(false);
      }
    };

    loadServiceAccounts();

    return () => {
      cancelled = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [organizationId, projectId]);

  /* ------------------- Join service accounts <-> members ------------------- */
  // ProjectMemberResponseDto has no accountType, so it can't identify service
  // accounts on its own — but every service account IS a ProjectMember (added
  // via AddMemberToProject(allowServiceAccount: true)), so we can look up each
  // service account's Role / IsProjectAdmin by matching MemberId === user.id.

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

  /* --------------------------- Search / filter --------------------------- */

  const filteredAccounts = useMemo(() => {
    const term = searchTerm.trim().toLowerCase();

    return serviceAccounts.filter((account) => {
      const matchesSearch =
        !term ||
        account.name.toLowerCase().includes(term) ||
        (account.email ?? "").toLowerCase().includes(term);

      const matchesStatus =
        statusFilter === "all" ||
        (statusFilter === "active" && isActive(account)) ||
        (statusFilter === "inactive" && !isActive(account));

      return matchesSearch && matchesStatus;
    });
  }, [serviceAccounts, searchTerm, statusFilter]);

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

  /* -------------------------------- Actions -------------------------------- */

  const handleAddServiceAccount = () => {
    if (!projectId) return;
    // Create form (separate task) should ultimately call
    // InvitationBusiness.CreateAndAddServiceAccountToProject(organizationId, projectId, name, roleId, makeProjectAdmin).
    router.push(`/project_management/${projectId}/service_accounts/new`);
  };

  const handleManage = (accountId: number) => {
    if (!projectId) return;
    // Management form (separate task) should support at minimum calling
    // ProjectBusiness.DeleteServiceAccount(organizationId, projectId, accountId)
    // and UpdateProjectMemberRole for role changes.
    router.push(`/project_management/${projectId}/service_accounts/${accountId}`);
  };

  /* --------------------------------- Render -------------------------------- */

  return (
    <div className="p-6">
      <div className="card bg-base-100 border border-primary">
        <div className="card-body">
          {/* Header */}
          <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
            <div className="flex flex-col gap-3 sm:flex-row sm:items-center">
              <input
                type="text"
                placeholder="Search service accounts..."
                className="input input-bordered input-sm w-full sm:max-w-xs"
                value={searchTerm}
                onChange={(e) => setSearchTerm(e.target.value)}
              />

              <select
                className="select select-bordered select-sm w-full sm:w-48"
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value as StatusFilter)}
              >
                <option value="all">Status: All</option>
                <option value="active">Status: Active</option>
                <option value="inactive">Status: Inactive</option>
              </select>
            </div>

            <button
              className="btn btn-primary btn-sm sm:btn-md"
              onClick={handleAddServiceAccount}
              disabled={!projectId}
            >
              {t.translations.ADD_SERVICE_ACCOUNT}
            </button>
          </div>

          {/* Table */}
          <div className="mt-4 overflow-x-auto">
            <table className="table">
              <thead>
                <tr>
                  <th>Service Account</th>
                  <th>Status</th>
                  <th>Assigned Project Roles</th>
                  <th>Last Used</th>
                  <th className="text-right">Actions</th>
                </tr>
              </thead>
              <tbody>
                {loading ? (
                  <tr>
                    <td colSpan={5} className="py-8 text-center">
                      <span className="loading loading-spinner loading-md" />
                    </td>
                  </tr>
                ) : paginatedItems.length === 0 ? (
                  <tr>
                    <td colSpan={5} className="py-8 text-center text-base-content/60">
                      {t.translations.NO_SERVICE_ACCOUNTS_FOUND}
                    </td>
                  </tr>
                ) : (
                  paginatedItems.map((account) => {
                    const active = isActive(account);
                    return (
                      <tr key={account.id}>
                        <td>
                          <p className="font-semibold">{account.name}</p>
                          <p className="text-sm text-base-content/60">{account.email}</p>
                        </td>
                        <td>
                          <span
                            className={`badge ${
                              active ? "badge-success" : "badge-warning"
                            } badge-sm font-medium`}
                          >
                            {active ? "Active" : "Inactive"}
                          </span>
                        </td>
                        <td>
                          <div className="flex flex-wrap gap-1">
                            {account.isProjectAdmin && (
                              <span className="badge badge-outline badge-sm">
                                Project Admin
                              </span>
                            )}
                            {account.role ? (
                              <span className="badge badge-outline badge-sm">
                                {account.role}
                              </span>
                            ) : (
                              !account.isProjectAdmin && (
                                <span className="text-sm text-base-content/50">—</span>
                              )
                            )}
                          </div>
                        </td>
                        <td>{formatRelativeLastUsed(account.lastLogin)}</td>
                        <td className="text-right">
                          <button
                            className="btn btn-outline btn-xs sm:btn-sm"
                            onClick={() => handleManage(account.id)}
                          >
                            Manage
                          </button>
                        </td>
                      </tr>
                    );
                  })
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
        </div>
      </div>
    </div>
  );
};

export default ProjectServiceAccountsTable;