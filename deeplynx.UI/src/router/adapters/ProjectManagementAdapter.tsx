// page.tsx today: notFound() if no :id; redirect("/") if id isn't numeric;
// redirect("/select-org") if org cookie missing/unparseable;
// requireProjectAdminServer (isSysAdmin || isOrgAdmin || isProjectAdmin, else
// redirect /unauthorized) ; fetches project/members/roles/permissions
// (each independently try/caught, matching the original's error-swallowing);
// notFound() if project is null; renders <ProjectManagementClient ... />.
import { redirect, useLoaderData, type LoaderFunction } from "react-router-dom";
import ProjectManagementClient from "@/features/projects/management/ProjectManagementClient";
import {
  PermissionResponseDto,
  ProjectMemberResponseDto,
  ProjectResponseDto,
  RoleResponseDto,
} from "@/shared/types/responseDTOs";
import { getAllPermissions } from "@/shared/api/permissionServices";
import { getProject, getProjectMembers } from "@/shared/api/projectsServices";
import { getAllRoles } from "@/shared/api/roleServices";
import { getCurrentUser } from "@/shared/api/userServices";
import { readOrganizationId } from "@/core/router/session";
import NotFound from "@/core/router/NotFound";

type LoaderData =
  | { notFound: true }
  | {
      notFound: false;
      project: ProjectResponseDto;
      projectMembers: ProjectMemberResponseDto[];
      projectRoles: RoleResponseDto[];
      projectPermissions: PermissionResponseDto[];
    };

export const projectManagementLoader: LoaderFunction = async ({ params }) => {
  const id = params.id;
  if (!id) return { notFound: true } satisfies LoaderData;

  const projectId = Number(id);
  if (isNaN(projectId)) {
    throw redirect("/");
  }

  const organizationId = readOrganizationId();
  if (organizationId == null) {
    throw redirect("/select-org");
  }

  const currentUser = await getCurrentUser(organizationId, projectId);
  if (!currentUser.isSysAdmin && !currentUser.isOrgAdmin && !currentUser.isProjectAdmin) {
    throw redirect("/unauthorized");
  }

  let project: ProjectResponseDto | null = null;
  let projectMembers: ProjectMemberResponseDto[] = [];
  let projectRoles: RoleResponseDto[] = [];
  let projectPermissions: PermissionResponseDto[] = [];

  try {
    project = await getProject(organizationId, projectId, true);
  } catch (e) {
    console.error("[ProjectManagementAdapter] getProject failed:", e);
  }

  try {
    projectMembers = (await getProjectMembers(organizationId, projectId)).items;
  } catch (e) {
    console.error("getProjectMembers failed:", e);
  }

  try {
    const { items } = await getAllRoles(organizationId, projectId);
    projectRoles = items;
  } catch (e) {
    console.error("getAllRoles failed: ", e);
  }

  try {
    projectPermissions = await getAllPermissions(organizationId, projectId, undefined, true);
  } catch (e) {
    console.error("getAllPermissions failed: ", e);
  }

  if (!project) return { notFound: true } satisfies LoaderData;
  return {
    notFound: false,
    project,
    projectMembers,
    projectRoles,
    projectPermissions,
  } satisfies LoaderData;
};

export default function ProjectManagementAdapter() {
  const data = useLoaderData() as LoaderData;
  if (data.notFound) return <NotFound />;
  return (
    <ProjectManagementClient
      project={data.project}
      projectMembers={data.projectMembers}
      projectRoles={data.projectRoles}
      projectPermissions={data.projectPermissions}
    />
  );
}
