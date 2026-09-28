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
import { usePathname, useSearchParams } from "next/navigation";

export interface ProjectSession {
  projectId: string | number;
  projectName: string;
  banner?: string | null;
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

const PROJECT_SCOPED_PREFIXES = [
  "/project/",
  "/project_management/",
  "/upload_center",
  "/record_collections",
  "/project_insight",
  "/lattice/",
  "/data_schema/",
  "/record",
];

const isProjectScopedPath = (pathname: string): boolean =>
  PROJECT_SCOPED_PREFIXES.some(
    (prefix) => pathname === prefix || pathname.startsWith(prefix),
  );

const extractProjectIdFromPath = (
  pathname: string,
  searchParams?: URLSearchParams | ReturnType<typeof useSearchParams> | null,
): string | null => {
  const projectMatch = pathname.match(/^\/project\/([^/]+)/);
  if (projectMatch) return projectMatch[1];

  const managementMatch = pathname.match(/^\/project_management\/([^/]+)/);
  if (managementMatch) return managementMatch[1];

  if (pathname === "/record") {
    const fromQuery = searchParams?.get("projectId");
    if (fromQuery) return fromQuery;
  }

  return null;
};

export const ProjectSessionProvider = ({
  children,
}: {
  children: ReactNode;
}): React.JSX.Element => {
  const pathname = usePathname();
  const searchParams = useSearchParams();
  const [project, setProjectState] = useState<ProjectSession | null>(null);
  const [hasLoaded, setHasLoaded] = useState(false);
  const isClearingProjectRef = useRef(false);
  const prevPathnameRef = useRef<string | null>(null);

  const setProject = useCallback((proj: ProjectSession) => {
    if (isClearingProjectRef.current) return;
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

  // Initial hydration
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
        const currentPath = pathname ?? "";

        if (parsed && parsed.projectId) {
          const scoped = isProjectScopedPath(currentPath);
          const urlProjectId = extractProjectIdFromPath(currentPath, searchParams);
          const mismatched =
            urlProjectId !== null &&
            String(urlProjectId) !== String(parsed.projectId);

          if (scoped && !mismatched) {
            setProjectState(parsed);
          } else {
            localStorage.removeItem("projectSession");
            document.cookie = "projectSession=; path=/; max-age=0";
          }
        }
      } catch {
        console.warn("Failed to parse stored project session.");
      }
    }

    prevPathnameRef.current = pathname ?? null;
    setHasLoaded(true);
  }, []);

  // Navigation listener. Handles browser back/forward (and any other pathname change) 
  useEffect(() => {
    if (!hasLoaded) return;
    if (!pathname) return;
    if (prevPathnameRef.current === pathname) return;
    prevPathnameRef.current = pathname;

    if (!isProjectScopedPath(pathname)) {
      if (project) clearProject();
      return;
    }

    const urlProjectId = extractProjectIdFromPath(pathname, searchParams);
    if (
      urlProjectId !== null &&
      project &&
      String(project.projectId) !== String(urlProjectId)
    ) {
      clearProject();
    }
  }, [pathname, searchParams, hasLoaded]);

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
