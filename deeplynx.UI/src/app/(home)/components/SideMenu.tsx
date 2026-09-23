// src/app/(home)/components/SideMenu.tsx
"use client";

import React, { useCallback, useEffect, useState } from "react";
import Image from "next/image";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { isInsightHidden } from "@/app/lib/feature_flags";
import { useLanguage } from "@/app/contexts/Language";
import { useOrganizationSession } from "@/app/contexts/OrganizationSessionProvider";
import { useProjectSession } from "@/app/contexts/ProjectSessionProvider";
import {
  getAllProjects,
  getProjectLogoUrl,
} from "@/app/lib/client_service/projects_services.client";
import { ProjectAdminRoute } from "../rbac/RBACComponents";
import { BetaBadge } from "./BetaBadge";

import type { ProjectResponseDto } from "../types/responseDTOs";

import {
  AdjustmentsHorizontalIcon,
  ArrowUpTrayIcon,
  BeakerIcon,
  ChevronDownIcon,
  ChevronLeftIcon,
  ChevronRightIcon,
  ChevronUpIcon,
  FolderIcon,
  PresentationChartLineIcon,
  RectangleGroupIcon,
  SparklesIcon,
  TableCellsIcon,
  XMarkIcon,
} from "@heroicons/react/24/outline";

/* -------------------------------------------------------------------------- */
/*                                   Types                                    */
/* -------------------------------------------------------------------------- */

interface SideMenuProps {
  onToggle: (isCollapsed: boolean) => void;
  mobileOpen?: boolean;
  onMobileClose?: () => void;
}

/* -------------------------------------------------------------------------- */
/*                               Helper Constants                             */
/* -------------------------------------------------------------------------- */

const orgAllowedPaths = ["/organization_management"];

/* -------------------------------------------------------------------------- */
/*                               SideMenu Component                           */
/* -------------------------------------------------------------------------- */

const SideMenu: React.FC<SideMenuProps> = ({
  onToggle,
  mobileOpen = false,
  onMobileClose,
}) => {
  /* --------------------------------- Hooks -------------------------------- */

  const { t } = useLanguage();
  const router = useRouter();
  const pathname = usePathname();

  const { project, setProject } = useProjectSession();
  const { organization } = useOrganizationSession();

  const isOrgPortalRoute = pathname?.startsWith("/organization_management");

  /* --------------------------------- State -------------------------------- */

  const [selectedItem, setSelectedItem] = useState<string>("");
  const [isCollapsed, setIsCollapsed] = useState<boolean>(isOrgPortalRoute);
  const [isProjectsExpanded, setIsProjectsExpanded] = useState<boolean>(false);

  const [projects, setProjects] = useState<ProjectResponseDto[]>([]);
  const [loadingProjects, setLoadingProjects] = useState(false);
  const [activeProject, setActiveProject] = useState<ProjectResponseDto>();
  const [projectLogoUrl, setProjectLogoUrl] = useState<string | null>(null);

  /* ---------------------------- Data Fetching ----------------------------- */

  const fetchProjects = useCallback(async () => {
    if (!organization) return;

    try {
      setLoadingProjects(true);
      const { items: data } = await getAllProjects(
        organization.organizationId as number,
        true,
      );
      setProjects(data);
    } catch (error) {
      console.error("Failed to fetch projects:", error);
    } finally {
      setLoadingProjects(false);
    }
  }, [organization, project]);

  /* -------------------------------- Effects ------------------------------- */

  // Fetch projects when organization changes
  useEffect(() => {
    fetchProjects();
  }, [fetchProjects]);

  // Clear project context and active project when organization changes
  useEffect(() => {
    if (organization) {
      setActiveProject(undefined);
      setProjectLogoUrl(null);
    }
  }, [organization]);

  // Sync activeProject with the project context
  useEffect(() => {
    if (project?.projectId && projects.length > 0) {
      const foundProject = projects.find(
        (p) => p.id.toString() === project.projectId,
      );
      if (foundProject) {
        setActiveProject(foundProject);
      } else {
        setActiveProject(undefined);
      }
    } else if (!project?.projectId) {
      setActiveProject(undefined);
    }
  }, [project, projects, setProject]);

  // Load project logo when active project changes
  useEffect(() => {
    const loadProjectLogo = async () => {
      if (!activeProject?.id) {
        setProjectLogoUrl(null);
        return;
      }

      try {
        const logoUrl = await getProjectLogoUrl(activeProject.id as number);
        setProjectLogoUrl(logoUrl);
      } catch (error) {
        console.error("Failed to load project logo:", error);
        setProjectLogoUrl(null);
      }
    };

    loadProjectLogo();
  }, [activeProject?.id]);

  // Keep selectedItem in sync with pathname
  useEffect(() => {
    setSelectedItem(pathname);
  }, [pathname]);

  // Load selectedItem from localStorage on mount
  useEffect(() => {
    const savedItem = localStorage.getItem("selectedItem");
    if (savedItem) setSelectedItem(savedItem);
  }, []);

  // Persist selectedItem to localStorage
  useEffect(() => {
    localStorage.setItem("selectedItem", selectedItem);
  }, [selectedItem]);

  // Notify parent of collapse state (single source of truth)
  useEffect(() => {
    onToggle(isCollapsed);
  }, [isCollapsed, onToggle]);

  // Force collapsed state on org portal routes
  useEffect(() => {
    if (isOrgPortalRoute) {
      setIsCollapsed(true);
    }
  }, [isOrgPortalRoute]);

  useEffect(() => {
    if (mobileOpen && !isOrgPortalRoute) {
      setIsCollapsed(false);
    }
  }, [mobileOpen, isOrgPortalRoute]);

  /* ------------------------------- Handlers ------------------------------- */

  const toggleMenu = () => {
    // Lock collapsed on org portal
    if (isOrgPortalRoute) return;

    setIsCollapsed((prev) => !prev);
  };

  const handleProjectClick = (selectedProject: ProjectResponseDto) => {
    setProject({
      projectId: selectedProject.id.toString(),
      projectName: selectedProject.name,
    });
    setActiveProject(selectedProject);
    router.push(`/project/${selectedProject.id}`);
    onMobileClose?.();
  };

  const handleItemClick = (
    item: string,
    event: React.MouseEvent<HTMLElement>,
  ) => {
    if (isDisabled(item)) {
      event.preventDefault();
      return;
    }

    event.preventDefault();
    setSelectedItem(item);
    router.push(item);
    onMobileClose?.();
  };

  /* -------------------------- Derived / Helpers --------------------------- */

  const isDisabled = (targetPath: string) => {
    // Original home-page rule
    if (pathname === "/" && targetPath !== "/") return true;

    // On org portal, disable anything not explicitly allowed
    if (isOrgPortalRoute && !orgAllowedPaths.includes(targetPath)) return true;

    // Upload Center is disabled when the organization has file transfer disabled
    if (targetPath === "/upload_center" && organization?.disableFileTransfer)
      return true;

    // No project selected and in data catalog side bar should be disabled
    if (pathname === "/data_catalog/all_records" && !activeProject) return true;

    return false;
  };

  const getItemClass = (targetPath: string) => {
    const isExactMatch = selectedItem === targetPath;
    const isDynamicProject =
      targetPath === "/project/[id]" && /^\/project\/[^/]+$/.test(pathname);
    const isRecordCollectionsRoute =
      targetPath === "/record_collections" &&
      pathname?.startsWith("/record_collections");
    const isSelected = isExactMatch || isDynamicProject || isRecordCollectionsRoute;

    return [
      "flex items-center block py-2 px-4 rounded transition",
      isSelected ? "bg-info/30" : "hover:bg-info/30",
      isDisabled(targetPath)
        ? "pointer-events-none opacity-50 cursor-not-allowed"
        : "",
    ].join(" ");
  };

  // The route param is available immediately on navigation; the session
  // context can lag a render behind, which was sending Project Settings to
  // a stale/empty project id and landing on the wrong page.
  const pathProjectId = pathname?.match(/^\/project\/([^/]+)/)?.[1];
  const projectSettingsId = pathProjectId || project?.projectId || "";

  const isProjectActive = (projectId: string | number) => {
    const projectIdString = projectId.toString();
    const isOnProjectPage = pathname.match(/^\/project\/([^/]+)(?:\/|$)/)?.[1] === projectIdString;
    const isSessionProject = project?.projectId === projectIdString;
    return isOnProjectPage || isSessionProject;
  };

  /* --------------------------------- Main Render ---------------------------------- */

  return (
    <div
      className={`fixed top-20 bottom-0 left-0 lg:left-40 flex z-40 transition-transform duration-300 ${mobileOpen ? "translate-x-0" : "-translate-x-full lg:translate-x-0"
        }`}
    >
      <aside
        className={`h-full shadow-xl ${isCollapsed ? "w-22" : "w-[18rem] sm:w-[20rem] lg:w-64"
          } app-header-inverted brightness-120 text-neutral-content p-4 transition-all duration-300 flex flex-col overflow-y-auto`}
      >
        <div className="flex justify-end lg:hidden">
          <button
            type="button"
            className="btn btn-ghost btn-xs btn-circle"
            onClick={() => onMobileClose?.()}
            aria-label="Close navigation menu"
          >
            <XMarkIcon className="size-5" />
          </button>
        </div>
        {/* ----------------------------- Projects ---------------------------- */}
        {!isOrgPortalRoute && (
          <div className="mt-5">
            {/* Projects Header */}
            <div
              className="flex items-center justify-between py-2 px-4 cursor-pointer hover:bg-info/20 rounded transition"
              onClick={() => setIsProjectsExpanded(!isProjectsExpanded)}
            >
              <div className="flex items-center min-w-0 flex-1 gap-3">
                {/* Project Logo or Folder Icon */}
                {projectLogoUrl ? (
                  <div className="avatar flex-shrink-0">
                    <div className="w-8 h-8 rounded-lg overflow-hidden bg-base-100 flex items-center justify-center relative">
                      <Image
                        src={projectLogoUrl}
                        alt={activeProject?.name || "Project"}
                        fill
                        sizes="32px"
                        className="object-contain p-1"
                        onError={() => {
                          setProjectLogoUrl(null);
                        }}
                        unoptimized
                      />
                    </div>
                  </div>
                ) : (
                  <FolderIcon className="size-6 flex-shrink-0" />
                )}

                {!isCollapsed && (
                  <div className="flex flex-col min-w-0">
                    <span className="text-xs opacity-70">
                      {t.translations.PROJECTS}
                    </span>
                    <h1 className="text-lg font-bold truncate">
                      {project?.projectName || activeProject?.name || t.translations.NO_PROJECT}
                    </h1>
                  </div>
                )}
              </div>
              {!isCollapsed && (
                <button data-testid="project-select" className="btn btn-ghost btn-xs btn-circle flex-shrink-0">
                  {isProjectsExpanded ? (
                    <ChevronUpIcon className="size-4" />
                  ) : (
                    <ChevronDownIcon className="size-4" />
                  )}
                </button>
              )}
            </div>

            {/* Projects List */}
            {!isCollapsed && isProjectsExpanded && (
              <ul className="mt-2 space-y-1 max-h-64 overflow-y-auto border border-white/10 rounded-lg ">
                {loadingProjects ? (
                  <li className="py-2 px-4 text-sm text-neutral-content/70">
                    <span className="loading loading-spinner loading-sm"></span>
                    <span className="ml-2">{t.translations.LOADING}</span>
                  </li>
                ) : projects.length === 0 ? (
                  <li className="py-2 px-4 text-sm text-base-content/70">
                    {t.translations.NO_PROJECT_FOUND}
                  </li>
                ) : (
                  projects.map((proj) => (
                    <li key={proj.id}>
                      <button
                        onClick={() => handleProjectClick(proj)}
                        className={`w-full text-left py-2 px-4 rounded transition text-sm flex items-center ${isProjectActive(proj.id)
                          ? "bg-info/30 text-neutral-content font-semibold"
                          : "hover:bg-info/20 text-neutral-content"
                          }`}
                      >
                        <span className="truncate">{proj.name}</span>
                        {isProjectActive(proj.id) && (
                          <span className="ml-auto badge badge-xs flex-shrink-0">
                            {t.translations.ACTIVE}
                          </span>
                        )}
                      </button>
                    </li>
                  ))
                )}
              </ul>
            )}
          </div>
        )}

        {/* ------------------------------ Menu ------------------------------- */}
        <ul className="mt-8 text-secondary-content">
          {/* Project Dashboard */}
          <li>
            <Link
              href={`/project/${project?.projectId}`}
              prefetch={false}
              onClick={(e) =>
                handleItemClick(`/project/${project?.projectId}`, e)
              }
              className={getItemClass(`/project/${project?.projectId}`)}
            >
              <RectangleGroupIcon className="size-6" />
              {!isCollapsed && (
                <p className="ml-2">{t.translations.PROJECT_DASHBOARD}</p>
              )}
            </Link>
          </li>

          {/* Upload Center */}
          <li className="mt-2">
            <Link
              href="/upload_center"
              onClick={() => onMobileClose?.()}
              className={getItemClass("/upload_center")}
            >
              <ArrowUpTrayIcon className="size-6" />
              {!isCollapsed && (
                <p className="ml-2">{t.translations.UPLOAD_CENTER}</p>
              )}
            </Link>
          </li>

          {/* Record Collections */}
          <li className="mt-2">
            <Link
              href="/record_collections"
              onClick={() => onMobileClose?.()}
              className={getItemClass("/record_collections")}
            >
              <FolderIcon className="size-6" />
              {!isCollapsed && (
                <>
                  <p className="ml-2">{t.translations.RECORD_COLLECTIONS}</p>
                  <BetaBadge size="xs" className="ml-auto" />
                </>
              )}
            </Link>
          </li>

          {/* TimeseriesViewer */}
          <li className="mt-2">
            <Link
              href="/timeseries_viewer"
              onClick={() => onMobileClose?.()}
              className={getItemClass("/timeseries_viewer")}
            >
              <PresentationChartLineIcon className="size-6" />
              {!isCollapsed && (
                <p className="ml-2">{t.translations.TIMESERIES_VIEWER}</p>
              )}
            </Link>
          </li>

          {/* Project Settings (Admin only) */}
          <ProjectAdminRoute>
            <li className="mt-2">
              <Link aria-label="Project Settings"
                href={`/project_management/${projectSettingsId}`}
                onClick={(e) =>
                  handleItemClick(`/project_management/${projectSettingsId}`, e)
                }
                className={getItemClass(`/project_management/${projectSettingsId}`)}
              >
                <AdjustmentsHorizontalIcon className="size-6" />
                {!isCollapsed && (
                  <p className="ml-2">{t.translations.PROJECT_SETTINGS}</p>
                )}
              </Link>
            </li>
          </ProjectAdminRoute>

          {!isInsightHidden() && (
            <>
              {/* Project Insight */}
              <li className="mt-2">
                <Link
                  href="/project_insight"
                  onClick={() => onMobileClose?.()}
                  className={getItemClass("/project_insight")}
                >
                  <SparklesIcon className="size-6" />
                  {!isCollapsed && (
                    <>
                      <p className="ml-2">Insight</p>
                      <BetaBadge size="xs" className="ml-auto" />
                    </>
                  )}
                </Link>
              </li>

              {/* Lattice */}
              <li className="mt-2">
                <Link
                  href="/lattice/decisions"
                  onClick={() => onMobileClose?.()}
                  className={getItemClass("/lattice/decisions")}
                >
                  <BeakerIcon className="size-6" />
                  {!isCollapsed && (
                    <>
                      <p className="ml-2">Lattice</p>
                      <BetaBadge size="xs" className="ml-auto" />
                    </>
                  )}
                </Link>
              </li>
            </>
          )}

          {/* Ontology */}
          <li className="mt-2">
            <Link
              href="/data_schema/"
              onClick={() => onMobileClose?.()}
              className={getItemClass("/data_schema/")}
            >
              <TableCellsIcon className="size-6" />
              {!isCollapsed && <p className="ml-2">Data Schema</p>}
            </Link>
          </li>
        </ul>
      </aside>

      {/* ---------------------------- Toggle Tab ----------------------------- */}
      <div
        className="hidden lg:flex h-8 w-4 app-header brightness-120 text-neutral-content items-center justify-center cursor-pointer rounded-r-md mt-16"
        onClick={toggleMenu}
      >
        {isCollapsed ? (
          <ChevronRightIcon className="size-6" />
        ) : (
          <ChevronLeftIcon className="size-6" />
        )}
      </div>
    </div>
  );
};

export default SideMenu;