// src/app/(home)/project_management/[id]/service_accounts/ProjectServiceAccountsTable.tsx

"use client";

import { useEffect, useMemo, useState } from "react";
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
import { getAllUsers } from "@/app/lib/client_service/user_services.client";
/* -------------------------------------------------------------------------- */
/*                                   Types                                    */
/* -------------------------------------------------------------------------- */

interface Props {
  project: ProjectResponseDto | null;
  projectMembers: ProjectMemberResponseDto[];
}

interface ServiceAccountRow extends UserResponseDto {
  isProjectAdmin: boolean;
}

/* -------------------------------------------------------------------------- */
/*                                  Helpers                                   */
/* -------------------------------------------------------------------------- */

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
  const { organization } = useOrganizationSession();

  const organizationId = organization?.organizationId
    ? Number(organization.organizationId)
    : undefined;
  const projectId = project?.id ? Number(project.id) : undefined;

  const [rawServiceAccounts, setRawServiceAccounts] = useState<UserResponseDto[]>([]);
  const [loading, setLoading] = useState(false);

  const [searchTerm, setSearchTerm] = useState("");

  useEffect(() => {
    if (!organizationId || !projectId) return;

    let cancelled = false;

    const loadServiceAccounts = async () => {
      setLoading(true);
      try {
        const { items } = await getAllUsers(
          organizationId,
          projectId,
          false,
          true,
          false,
        );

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
  }, [organizationId, projectId]);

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
    if (!term) return serviceAccounts;

    return serviceAccounts.filter((account) =>
      account.name.toLowerCase().includes(term),
    );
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
          <h2 className="text-2xl font-bold">
            Service Accounts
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
              disabled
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
                  <th>Assigned Project Roles</th>
                  <th>Last Modified</th>
                  <th className="text-right">Actions</th>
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
                              Admin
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
                      {/* NOTE: still sourced from lastLogin — flagged previously as
                          the only timestamp available on UserResponseDto. */}
                      <td>{formatRelativeLastUsed(account.lastLogin)}</td>
                      <td className="text-right">
                        <button
                          className="btn btn-outline btn-xs sm:btn-sm"
                          disabled
                        >
                          Manage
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
        </div>
      </div>
    </div>
  );
};

export default ProjectServiceAccountsTable;