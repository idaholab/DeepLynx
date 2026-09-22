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

  let projects: ProjectResponseDto[] = [];
  try {
    const { items } = await getAllProjects(organizationId, true);
    projects = items.map(mapToProjectResponseDtos);
  } catch (e) {
    console.error("getAllProjects failed:", e);
  }

  let groups: GroupResponseDto[] = [];
  try {
    const { items } = await getAllGroups(organizationId, true);
    groups = items;
  } catch (e) {
    console.error("getAllGroups failed:", e);
  }

  let roles: RoleResponseDto[] = [];
  let permissions: PermissionResponseDto[] = [];
  let labels: SensitivityLabelsDto[] = [];
  try {
    const { items } = await getAllOrgRoles(organizationId);
    roles = items;
    permissions = await getAllOrgPermissions(organizationId, true);
    labels = await getAllSensitivityLabelsOrg(organizationId);
  } catch (e) {
    console.error("Failed to fetch roles or permissions:", e);
  }

  const members = (await getAllUsers(undefined, organizationId)).items as UserResponseDto[];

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
