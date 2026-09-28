// Pure DTO mapping helper shared by page.tsx (Next, still present pre-cutover)
// and HomeAdapter (Vite route adapter). Extracted so importing it doesn't pull
// server_service/*.server.ts (and its "server-only" guard) into the client bundle.
import { ProjectResponseDto } from "./types/responseDTOs";

export function mapToProjectResponseDtos(
  p: ProjectResponseDto,
): ProjectResponseDto {
  return {
    id: String(p.id),
    name: p.name ?? "",
    description: p.description ?? "",
    abbreviation: p.abbreviation ?? "",
    lastUpdatedAt: p.lastUpdatedAt,
    lastUpdatedBy: p.lastUpdatedBy ?? "",
    isArchived: p.isArchived,
    organizationId: p.organizationId,
  };
}
