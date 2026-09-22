// page.tsx today: redirect /select-org if org cookie missing/unparseable;
// requireOrgAdminServer (isSysAdmin || isOrgAdmin, else redirect
// /unauthorized); fetches projects/groups/roles/permissions/labels/members;
// picks initialSelectedProject from ?fromProject or projects[0]; renders
// <OrganizationManagmentClient key={organizationId} ... />.
import { redirect, useLoaderData, type LoaderFunction } from "react-router-dom";
import OrganizationManagmentClient from "@/app/(home)/organization_management/OrganizationManagementClient";
import { mapToProjectResponseDtos } from "@/app/(home)/dtoMappers";
import {
  GroupResponseDto,
  PermissionResponseDto,
  ProjectResponseDto,
  RoleResponseDto,
  SensitivityLabelsDto,
  UserResponseDto,
} from "@/app/(home)/types/responseDTOs";
import { getAllGroups } from "@/app/lib/client_service/group_services.client";
import { getAllOrgPermissions } from "@/app/lib/client_service/permission_services.client";
import { getAllProjects } from "@/app/lib/client_service/projects_services.client";
import { getAllOrgRoles } from "@/app/lib/client_service/role_services.client";
import { getAllSensitivityLabelsOrg } from "@/app/lib/client_service/sensitivity_labels_services.client";
import { getAllUsers, getCurrentUser } from "@/app/lib/client_service/user_services.client";
import { readOrganizationId } from "@/router/session";

type LoaderData = {
  organizationId: number;
  members: UserResponseDto[];
  projects: ProjectResponseDto[];
  groups: GroupResponseDto[];
  roles: RoleResponseDto[];
  initialSelectedProject: ProjectResponseDto | undefined;
  permissions: PermissionResponseDto[];
  labels: SensitivityLabelsDto[];
};

export const organizationManagementLoader: LoaderFunction = async ({ request }) => {
  const organizationId = readOrganizationId();
  if (organizationId == null) {
    throw redirect("/select-org");
  }

  const currentUser = await getCurrentUser(organizationId);
  if (!currentUser.isSysAdmin && !currentUser.isOrgAdmin) {
    throw redirect("/unauthorized");
  }

  // These six calls are independent of each other — fetch them in parallel
  // instead of one after another to avoid a 7-request network waterfall.
  const [
    projectsResult,
    groupsResult,
    rolesResult,
    permissionsResult,
    labelsResult,
    membersResult,
  ] = await Promise.all([
    getAllProjects(organizationId, true).catch((e) => {
      console.error("getAllProjects failed:", e);
      return null;
    }),
    getAllGroups(organizationId, true).catch((e) => {
      console.error("getAllGroups failed:", e);
      return null;
    }),
    getAllOrgRoles(organizationId).catch((e) => {
      console.error("getAllOrgRoles failed:", e);
      return null;
    }),
    getAllOrgPermissions(organizationId, true).catch((e) => {
      console.error("getAllOrgPermissions failed:", e);
      return null;
    }),
    getAllSensitivityLabelsOrg(organizationId).catch((e) => {
      console.error("getAllSensitivityLabelsOrg failed:", e);
      return null;
    }),
    getAllUsers(organizationId),
  ]);

  const projects: ProjectResponseDto[] = projectsResult
    ? projectsResult.items.map(mapToProjectResponseDtos)
    : [];
  const groups: GroupResponseDto[] = groupsResult?.items ?? [];
  const roles: RoleResponseDto[] = rolesResult?.items ?? [];
  const permissions: PermissionResponseDto[] = permissionsResult ?? [];
  const labels: SensitivityLabelsDto[] = labelsResult ?? [];
  const members = membersResult.items as UserResponseDto[];

  const fromProject = new URL(request.url).searchParams.get("fromProject") ?? "";
  const initialSelectedProject = fromProject
    ? projects.find((p) => String(p.id) === fromProject) || projects[0]
    : projects[0];

  return {
    organizationId,
    members,
    projects,
    groups,
    roles,
    initialSelectedProject,
    permissions,
    labels,
  } satisfies LoaderData;
};

export default function OrganizationManagementAdapter() {
  const data = useLoaderData() as LoaderData;
  return (
    <OrganizationManagmentClient
      key={data.organizationId}
      members={data.members}
      initialProjects={data.projects}
      initialGroups={data.groups}
      initialRoles={data.roles}
      initialSelectedProject={data.initialSelectedProject}
      initialPermissions={data.permissions}
      initialLabels={data.labels}
    />
  );
}
