import { redirect } from "react-router-dom";

// Browser-side equivalents of the cookie reads every ported page.tsx used to
// do via next/headers' cookies(). Loaders run before React mounts, so they
// can't use OrganizationSessionProvider/ProjectSessionProvider's context —
// read the same storage (cookie, falling back to localStorage) directly,
// mirroring each provider's own dual-read.
function readStored(name: string): string | null {
  const fromCookie = document.cookie
    .split("; ")
    .find((row) => row.startsWith(`${name}=`))
    ?.split("=")[1];
  if (fromCookie) return decodeURIComponent(fromCookie);
  return localStorage.getItem(name);
}

export function readOrganizationId(): number | undefined {
  const raw = readStored("organizationSession");
  if (!raw) return undefined;
  try {
    const id = Number(JSON.parse(raw).organizationId);
    return Number.isFinite(id) ? id : undefined;
  } catch {
    return undefined;
  }
}

export function readProjectId(): number | undefined {
  const raw = readStored("projectSession");
  if (!raw) return undefined;
  try {
    const id = Number(JSON.parse(raw).projectId);
    return Number.isFinite(id) ? id : undefined;
  } catch {
    return undefined;
  }
}

// Client-side equivalent of record_collections/serverContext.ts's
// getRecordCollectionsRouteContext(): same redirect targets, same order
// (missing/unparseable org cookie -> /select-org, missing projectId -> /).
export function requireRecordCollectionsContext(): {
  organizationId: number;
  projectId: number;
} {
  const organizationId = readOrganizationId();
  if (organizationId === undefined) {
    throw redirect("/select-org");
  }

  const projectId = readProjectId();
  if (projectId === undefined) {
    throw redirect("/");
  }

  return { organizationId, projectId };
}
