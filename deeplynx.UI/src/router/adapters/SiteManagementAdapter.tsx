// page.tsx today: reads organizationId from the org cookie (no redirect if
// missing); requireSystemAdminServer (isSysAdmin only, else redirect
// /unauthorized); fetches organizations/applications/members/projects;
// initialSelectedProjects from the project cookie; renders <SysAdminClient ... />.
import { redirect, useLoaderData, type LoaderFunction } from "react-router-dom";
import SysAdminClient from "@/app/(home)/site_management/SysAdminClient";
import {
  OauthApplicationResponseDto,
  OrganizationResponseDto,
  PaginatedResponse,
  UserResponseDto,
} from "@/app/(home)/types/responseDTOs";
import { getAllOauthApplications } from "@/app/lib/client_service/oauth_services.client";
import { getAllOrganizations } from "@/app/lib/client_service/organization_services.client";
import { getAllProjects } from "@/app/lib/client_service/projects_services.client";
import { getAllUsers, getCurrentUser } from "@/app/lib/client_service/user_services.client";
import { readOrganizationId, readProjectId } from "@/router/session";

type LoaderData = {
  organizations: OrganizationResponseDto[];
  applications: PaginatedResponse<OauthApplicationResponseDto>;
  members: UserResponseDto[];
  initialProjects: { id: string; name: string }[];
  initialSelectedProjects: string[];
};

export const siteManagementLoader: LoaderFunction = async () => {
  const organizationId = readOrganizationId();

  const currentUser = await getCurrentUser(organizationId);
  if (!currentUser.isSysAdmin) {
    throw redirect("/unauthorized");
  }

  // These four calls are independent of each other — fetch them in parallel
  // instead of one after another to avoid a 5-request network waterfall.
  const [organizationsPage, applications, membersPage, { items: projects }] =
    await Promise.all([
      getAllOrganizations(),
      getAllOauthApplications(),
      getAllUsers(),
      getAllProjects(organizationId as number),
    ]);
  const initialProjects = projects.map((p) => ({ id: String(p.id), name: p.name }));

  const projectId = readProjectId();
  const initialSelectedProjects = projectId != null ? [String(projectId)] : [];

  return {
    organizations: organizationsPage.items,
    applications,
    members: membersPage.items,
    initialProjects,
    initialSelectedProjects,
  } satisfies LoaderData;
};

export default function SiteManagementAdapter() {
  const data = useLoaderData() as LoaderData;
  return (
    <SysAdminClient
      organizations={data.organizations}
      applications={data.applications}
      members={data.members}
      initialProjects={data.initialProjects}
      initialSelectedProjects={data.initialSelectedProjects}
    />
  );
}
