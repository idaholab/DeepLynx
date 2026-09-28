// page.tsx today: notFound() if no :id (roleId/fromProject/search parsed but
// unused/dead); renders <RoleSettingsClient projectId={id} />.
import { useParams } from "react-router-dom";
import RoleSettingsClient from "@/features/projects/detail/project-settings/project-roles/RoleSettingsClient";
import NotFound from "@/core/router/NotFound";

export default function ProjectRolesAdapter() {
  const { id } = useParams<{ id: string }>();
  if (!id) return <NotFound />;
  return <RoleSettingsClient projectId={id} />;
}
