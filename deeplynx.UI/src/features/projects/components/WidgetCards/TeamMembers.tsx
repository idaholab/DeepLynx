import { ProjectMemberResponseDto } from "@/shared/types/responseDTOs";
import { Column } from "@/shared/types/types";
import { useLanguage } from "@/core/providers/Language";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import { getProjectMembers } from "@/shared/api/projectsServices";
import React, { useEffect, useState } from "react";
import AvatarCell from "@/shared/components/Avatar";
import GenericTable from "@/shared/components/GenericTable";
import Link from "next/link";
import PaginationControls from "@/shared/components/PaginationControls";
import { useLocalPagination } from "@/shared/hooks/useLocalPagination";
import { paths } from "@/core/router/paths";
import { ProjectAdminRoute } from "@/shared/rbac/RBACComponents";

const TeamMembersWidget: React.FC = () => {
  const [users, setUsers] = useState<ProjectMemberResponseDto[]>([]);
  const { project } = useProjectSession();
  const { t } = useLanguage();
  const { organization } = useOrganizationSession();

  useEffect(() => {
    const fetchAllUsers = async () => {
      try {
        const data = await getProjectMembers(
          organization?.organizationId as number,
          project?.projectId as number,
        );
        setUsers(data.items);
      } catch (error) {
        console.error("Failed to fetch projects:", error);
      }
    };

    if (organization?.organizationId && project?.projectId) {
      fetchAllUsers();
    }
  }, [organization?.organizationId, project?.projectId]);

  const teamMemberRows: ProjectMemberResponseDto[] = users.map((user) => ({
    id: user.memberId,
    name: user.name,
    email: user.email,
    role: user.isProjectAdmin
      ? "Admin"
      : (user.role ?? t.translations.NOT_AVAILABLE),
    type: "user",
  }));

  const teamMemberColumns: Column<ProjectMemberResponseDto>[] = [
    {
      header: t.translations.NAME,
      data: "name",
      cell: (row) => (
        <div className="flex items-center gap-3">
          <div className="avatar">
            <div className="mask mask-circle h-10 w-10">
              <AvatarCell name={row.name} />
            </div>
          </div>
          <div>{row.name}</div>
        </div>
      ),
      sortable: true,
    },
    {
      header: t.translations.EMAIL,
      data: "email",
      sortable: true,
    },
    {
      header: t.translations.ROLE,
      data: "role",
      sortable: true,
    },
  ];

  const {
    currentPage,
    pageSize,
    paginatedItems,
    totalPages,
    setCurrentPage,
    setPageSize,
  } = useLocalPagination({
    items: teamMemberRows,
    initialPageSize: 4,
  });

  return (
    <div className="card">
      <div className="card-body">
        <div className="flex justify-between">
          <h2 className="card-title flex items-center">
            {t.translations.TEAM_MEMBERS}
          </h2>
          <ProjectAdminRoute>
            <Link
              href={paths.projectManagement({
                orgId: organization?.organizationId ?? "",
                projectId: project?.projectId ?? "",
              })}
              className="btn btn-outline btn-secondary"
            >
              {t.translations.MANAGE}
            </Link>
          </ProjectAdminRoute>
        </div>
        <GenericTable columns={teamMemberColumns} data={paginatedItems} />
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
  );
};
export default TeamMembersWidget;
