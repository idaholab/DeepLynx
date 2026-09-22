// page.tsx today: notFound() if no :id (roleId/fromProject/search parsed but
// unused/dead); renders <RoleSettingsClient projectId={id} />.
import { useParams } from "react-router-dom";
import RoleSettingsClient from "@/app/(home)/project/[id]/project_settings/project_roles/RoleSettingsClient";
import NotFound from "@/router/NotFound";

export default function ProjectRolesAdapter() {
  const { id } = useParams<{ id: string }>();
  if (!id) return <NotFound />;
  return <RoleSettingsClient projectId={id} />;
}
