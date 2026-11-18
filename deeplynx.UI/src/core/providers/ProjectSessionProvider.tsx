// src/core/providers/ProjectSessionProvider.tsx
"use client";

import React, {
  createContext,
  useContext,
  useEffect,
  useState,
  useCallback,
  useMemo,
  useRef,
} from "react";
import type { ReactNode, Context } from "react";
import { useParams, usePathname } from "next/navigation";
import { getProject } from "@/shared/api/projectsServices";
import { isProjectOptionalRoute } from "@/core/router/projectOptionalRoutes";

export interface ProjectSession {
  projectId: string | number;
  projectName: string;
  banner?: string | null;
  /**
   * Organization the project belongs to. Stamped by the provider from the
   * route, so a project kept on an org-level page (see
   * projectOptionalRoutes.ts) is never shown under a different org.
   */
  orgId?: string | number;
}

interface ProjectSessionContextType {
  project: ProjectSession | null;
  setProject: (project: ProjectSession) => void;
  clearProject: () => void;
  hasLoaded: boolean;
}

const ProjectSessionContext: Context<ProjectSessionContextType | undefined> =
  createContext<ProjectSessionContextType | undefined>(undefined);

export const useProjectSession = (): ProjectSessionContextType => {
  const context = useContext(ProjectSessionContext);
  if (!context) {
    throw new Error(
      "useProjectSession must be used within a ProjectSessionProvider",
    );
  }
  return context;
};

export const ProjectSessionProvider = ({
  children,
}: {
  children: ReactNode;
}): React.JSX.Element => {
  const { orgId: urlOrgId, projectId: urlProjectId } = useParams<{
    orgId?: string;
    projectId?: string;
  }>();
  const pathname = usePathname();
  const [project, setProjectState] = useState<ProjectSession | null>(null);
  const [hasLoaded, setHasLoaded] = useState(false);
  const isClearingProjectRef = useRef(false);
  // Read through a ref so setProject stays a stable callback.
  const urlOrgIdRef = useRef(urlOrgId);
  urlOrgIdRef.current = urlOrgId;

  const setProject = useCallback((input: ProjectSession) => {
    if (isClearingProjectRef.current) return;
    const proj: ProjectSession = { ...input, orgId: input.orgId ?? urlOrgIdRef.current };
    setProjectState(proj);
    const serialized = JSON.stringify(proj);

    localStorage.setItem("projectSession", serialized);

    const maxAge = 30 * 24 * 60 * 60;
    document.cookie = `projectSession=${encodeURIComponent(
      serialized,
    )}; path=/; max-age=${maxAge}; SameSite=Lax`;
  }, []);

  const clearProject = useCallback(() => {
    isClearingProjectRef.current = true;
    setProjectState(null);
    localStorage.removeItem("projectSession");
    document.cookie = "projectSession=; path=/; max-age=0";
    setTimeout(() => {
      isClearingProjectRef.current = false;
    }, 250);
  }, []);

  // Initial hydration — just restore whatever was last stored; the
  // URL-driven effect below reconciles it against the current route on the
  // very next render (including clearing it if the route isn't scoped to a
  // project at all).
  useEffect(() => {
    const storedLocal = localStorage.getItem("projectSession");
    const storedCookie = document.cookie
      .split("; ")
      .find((row) => row.startsWith("projectSession="))
      ?.split("=")[1];

    const stored =
      storedLocal || (storedCookie ? decodeURIComponent(storedCookie) : null);

    if (stored) {
      try {
        const parsed: ProjectSession | null = JSON.parse(stored);
        if (parsed && parsed.projectId) {
          setProjectState(parsed);
        }
      } catch {
        console.warn("Failed to parse stored project session.");
      }
    }

    setHasLoaded(true);
  }, []);

  // URL is the source of truth for which project is "current": no
  // :projectId in the route clears it, a :projectId that disagrees with
  // what's stored fetches and replaces it (covers deep links, org/project
  // switch, and browser back/forward alike). The one exception is the
  // project-optional org pages (Search, Query Builder): they keep the
  // selected project as long as it belongs to the org in the URL.
  const onProjectOptionalRoute = isProjectOptionalRoute(pathname);

  useEffect(() => {
    if (!hasLoaded) return;

    if (!urlProjectId) {
      if (!project) return;
      if (
        onProjectOptionalRoute &&
        project.orgId != null &&
        String(project.orgId) === String(urlOrgId)
      ) {
        return;
      }
      // A route transition briefly renders with the *previous* route's
      // params (useParams() lags the just-initiated navigation by a tick)
      // while `project` already reflects an optimistic setProject() from a
      // switcher click. Treating that transient render as "left the
      // project" clears state that's about to be correct again as soon as
      // the new route's params land. Deferring — and letting the next
      // effect run cancel it — means a genuine project-less route still
      // clears, just a beat later, while a same-tick navigation never does.
      const timeoutId = setTimeout(() => {
        clearProject();
      }, 300);
      return () => clearTimeout(timeoutId);
    }

    if (project && String(project.projectId) === String(urlProjectId)) {
      // Backfill orgId on a session stored before it was tracked, so leaving
      // for Search doesn't drop it.
      if (project.orgId == null && urlOrgId) setProject(project);
      return;
    }

    if (!urlOrgId) return;

    let cancelled = false;
    getProject(Number(urlOrgId), Number(urlProjectId))
      .then((fetched) => {
        if (cancelled) return;
        setProject({
          projectId: fetched.id,
          projectName: fetched.name,
          banner: fetched.banner ?? null,
        });
      })
      .catch((error) => {
        console.error("Failed to load project from URL:", error);
      });

    return () => {
      cancelled = true;
    };
  }, [
    urlOrgId,
    urlProjectId,
    onProjectOptionalRoute,
    hasLoaded,
    project,
    setProject,
    clearProject,
  ]);

  const value = useMemo(
    () => ({ project, setProject, clearProject, hasLoaded }),
    [project, setProject, clearProject, hasLoaded],
  );

  return (
    <ProjectSessionContext.Provider value={value}>
      {children}
    </ProjectSessionContext.Provider>
  );
};
