// page.tsx today: notFound() if no :id; otherwise renders a placeholder
// (no Client component wired up yet in the Next app either).
import { useParams } from "react-router-dom";
import NotFound from "@/core/router/NotFound";

export default function NewRoleAdapter() {
  const { id } = useParams<{ id: string }>();
  if (!id) return <NotFound />;
  return <div>Place holder</div>;
}
