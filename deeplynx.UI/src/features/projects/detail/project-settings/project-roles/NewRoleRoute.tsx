// page.tsx today: notFound() if no :id; otherwise renders a placeholder
// (no Client component wired up yet in the Next app either).
import { useParams } from "react-router-dom";
import NotFound from "@/core/router/NotFound";

export default function NewRoleRoute() {
  const { projectId } = useParams<{ projectId: string }>();
  if (!projectId) return <NotFound />;
  return <div>Place holder</div>;
}
