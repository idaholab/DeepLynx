// src/app/(home)/components/SideMenu.tsx
"use client";

/**
 * Per the mockup: single persistent sidebar, no flyout, no icon-only
 * collapsed state, no in-sidebar project switcher/expander (project
 * switching now happens via the header dropdown in LayoutShell.tsx).
 *
 * Sections: ORGANIZATION (Dashboard, Management) - always visible.
 * DATA - Search always visible; Upload / Records Collections / AI Chat /
 * Knowledge Graph appear once a project is selected. PROJECT and TOOLS
 * sections also only appear once a project is selected, matching the old
 * flyout only existing once a project was chosen.
 *
 * No BETA badges - mockup doesn't show any, so they're dropped (resolves
 * the open question from the ticket).
 *
 * Icon choices for the new items were picked to visually match the
 * mockup; flag with design if any read wrong: AI Chat = chat bubble,
 * Knowledge Graph = share/nodes, Project Dashboard = home, Project
 * Management = grid, Data Governance = shield.
 */

import React, { useEffect, useState } from "react";
import Image from "next/image";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { isInsightHidden } from "@/app/lib/feature_flags";
import { useLanguage } from "@/app/contexts/Language";
import { useOrganizationSession } from "@/app/contexts/OrganizationSessionProvider";
import { useProjectSession } from "@/app/contexts/ProjectSessionProvider";
import { getNexusScalarUrl } from "@/app/lib/api-version";
import { OrgAdminRoute, ProjectAdminRoute } from "../rbac/RBACComponents";

import {
  AdjustmentsHorizontalIcon,
  ArrowUpTrayIcon,
  ChatBubbleLeftRightIcon,
  CommandLineIcon,
  DocumentTextIcon,
  FolderIcon,
  HomeIcon,
  MagnifyingGlassIcon,
  PresentationChartLineIcon,
  ShareIcon,
  ShieldCheckIcon,
  Squares2X2Icon,
  UserGroupIcon,
  XMarkIcon,
} from "@heroicons/react/24/outline";

/* -------------------------------------------------------------------------- */
/*                                   Types                                    */
/* -------------------------------------------------------------------------- */

interface SideMenuProps {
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
  mobileOpen = false,
  onMobileClose,
}) => {
  /* --------------------------------- Hooks -------------------------------- */

  const { t } = useLanguage();
  const router = useRouter();
  const pathname = usePathname();

  const { project, clearProject } = useProjectSession();
  const { organization } = useOrganizationSession();

  const isOrgPortalRoute = pathname?.startsWith("/organization_management");
  const hasActiveProject = !!project?.projectId;

  /* --------------------------------- State -------------------------------- */

  const [selectedItem, setSelectedItem] = useState<string>("");

  /* -------------------------------- Effects ------------------------------- */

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

  /* ------------------------------- Handlers ------------------------------- */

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
    // On org portal, disable anything not explicitly allowed
    if (isOrgPortalRoute && !orgAllowedPaths.includes(targetPath)) return true;

    // Upload is disabled when the organization has file transfer disabled
    if (targetPath === "/upload_center" && organization?.disableFileTransfer)
      return true;

    return false;
  };

  const getItemClass = (targetPath: string) => {
    const isSelected =
      targetPath === "/" ? pathname === "/" : selectedItem === targetPath;

    return [
      "flex items-center py-1.5 px-2 text-[12px] rounded transition",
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

  const SectionHeader = ({ label }: { label: string }) => (
    <h2 className="px-2 mt-4 text-[11px] uppercase text-primary-content/60">
      {label}
    </h2>
  );

  /* --------------------------------- Main Render ---------------------------------- */

  return (
    <div
      className={`fixed top-20 bottom-0 left-0 flex z-40 transition-transform duration-300 ${
        mobileOpen ? "translate-x-0" : "-translate-x-full lg:translate-x-0"
      }`}
    >
      <aside className="h-full border-r border-white/10 w-64 lg:w-40 app-header-inverted text-primary-content py-4 transition-all duration-300 flex flex-col overflow-y-auto">
        <div className="flex justify-end px-2 lg:hidden">
          <button
            type="button"
            className="btn btn-ghost btn-xs btn-circle"
            onClick={() => onMobileClose?.()}
            aria-label="Close navigation menu"
          >
            <XMarkIcon className="size-5" />
          </button>
        </div>

        <nav className="flex-grow overflow-y-auto min-h-0">
          {/* ---------------------------- ORGANIZATION --------------------------- */}
          <SectionHeader label={t.translations.ORGANIZATION} />
          <ul className="mt-1 space-y-1">
            <li>
              <Link
                href="/"
                onClick={(e) => {
                  clearProject();
                  handleItemClick("/", e);
                }}
                className={getItemClass("/")}
              >
                <UserGroupIcon className="size-4" />
                <p className="ml-1.5">{t.translations.DASHBOARD}</p>
              </Link>
            </li>
            <OrgAdminRoute>
              <li>
                <Link
                  href="/organization_management"
                  onClick={(e) => handleItemClick("/organization_management", e)}
                  className={getItemClass("/organization_management")}
                >
                  <AdjustmentsHorizontalIcon className="size-4" />
                  <p className="ml-1.5">{t.translations.MANAGEMENT}</p>
                </Link>
              </li>
            </OrgAdminRoute>
          </ul>

          {/* -------------------------------- DATA -------------------------------- */}
          <SectionHeader label={t.translations.DATA} />
          <ul className="mt-1 space-y-1">
            <li>
              <Link
                href="/data_catalog/all_records"
                onClick={(e) => handleItemClick("/data_catalog/all_records", e)}
                className={getItemClass("/data_catalog/all_records")}
              >
                <MagnifyingGlassIcon className="size-4" />
                <p className="ml-1.5">{t.translations.SEARCH}</p>
              </Link>
            </li>

            {!isOrgPortalRoute && hasActiveProject && (
              <>
                <li>
                  <Link
                    href="/upload_center"
                    onClick={(e) => handleItemClick("/upload_center", e)}
                    className={getItemClass("/upload_center")}
                  >
                    <ArrowUpTrayIcon className="size-4" />
                    <p className="ml-1.5">Upload</p>
                  </Link>
                </li>

                <li>
                  <Link
                    href="/record_collections"
                    onClick={(e) => handleItemClick("/record_collections", e)}
                    className={getItemClass("/record_collections")}
                  >
                    <FolderIcon className="size-4" />
                    <p className="ml-1.5">Records Collections</p>
                  </Link>
                </li>

                {!isInsightHidden() && (
                  <>
                    <li>
                      <Link
                        href="/project_insight"
                        onClick={(e) => handleItemClick("/project_insight", e)}
                        className={getItemClass("/project_insight")}
                      >
                        <ChatBubbleLeftRightIcon className="size-4" />
                        <p className="ml-1.5">AI Chat</p>
                      </Link>
                    </li>

                    <li>
                      <Link
                        href="/lattice/decisions"
                        onClick={(e) => handleItemClick("/lattice/decisions", e)}
                        className={getItemClass("/lattice/decisions")}
                      >
                        <ShareIcon className="size-4" />
                        <p className="ml-1.5">Knowledge Graph</p>
                      </Link>
                    </li>
                  </>
                )}
              </>
            )}
          </ul>

          {/* ------------------------------ PROJECT ------------------------------ */}
          {!isOrgPortalRoute && hasActiveProject && (
            <>
              <SectionHeader label="PROJECT" />
              <ul className="mt-1 space-y-1">
                <li>
                  <Link
                    href={`/project/${project?.projectId}`}
                    prefetch={false}
                    onClick={(e) =>
                      handleItemClick(`/project/${project?.projectId}`, e)
                    }
                    className={getItemClass(`/project/${project?.projectId}`)}
                  >
                    <HomeIcon className="size-4" />
                    <p className="ml-1.5">{t.translations.DASHBOARD}</p>
                  </Link>
                </li>

                <ProjectAdminRoute>
                  <li>
                    <Link
                      aria-label="Project Management"
                      href={`/project_management/${projectSettingsId}`}
                      onClick={(e) =>
                        handleItemClick(
                          `/project_management/${projectSettingsId}`,
                          e,
                        )
                      }
                      className={getItemClass(
                        `/project_management/${projectSettingsId}`,
                      )}
                    >
                      <Squares2X2Icon className="size-4" />
                      <p className="ml-1.5">{t.translations.MANAGEMENT}</p>
                    </Link>
                  </li>
                </ProjectAdminRoute>
              </ul>

              {/* -------------------------------- TOOLS -------------------------------- */}
              <SectionHeader label="TOOLS" />
              <ul className="mt-1 space-y-1">
                <li>
                  <Link
                    href="/timeseries_viewer"
                    onClick={(e) => handleItemClick("/timeseries_viewer", e)}
                    className={getItemClass("/timeseries_viewer")}
                  >
                    <PresentationChartLineIcon className="size-4" />
                    <p className="ml-1.5">Visualize</p>
                  </Link>
                </li>

                <li>
                  <Link
                    href="/data_schema/"
                    onClick={(e) => handleItemClick("/data_schema/", e)}
                    className={getItemClass("/data_schema/")}
                  >
                    <ShieldCheckIcon className="size-4" />
                    <p className="ml-1.5">Data Governance</p>
                  </Link>
                </li>
              </ul>
            </>
          )}
        </nav>

        {/* ------------------------------ Bottom ------------------------------- */}
        <div className="mt-auto">
          <div className="mb-3 border-t border-white/10" />
          <ul className="flex gap-1 px-1">
            <li className="flex-1">
              <Link
                target="_blank"
                href={getNexusScalarUrl(process.env.NEXT_PUBLIC_API_URL ?? "")}
                prefetch={false}
                className="flex items-center justify-center w-full gap-1 py-1.5 px-1 rounded text-[13px] transition hover:bg-info/30"
              >
                <CommandLineIcon className="size-5" />
                <p>{t.translations.API}</p>
              </Link>
            </li>
            <li className="flex-1">
              <Link
                href={process.env.NEXT_PUBLIC_DOCS_PATH ?? "/docs"}
                className="flex items-center justify-center w-full gap-1 py-1.5 px-1 rounded text-[13px] transition hover:bg-info/30"
              >
                <DocumentTextIcon className="size-5" />
                <p>{t.translations.WIKI}</p>
              </Link>
            </li>
          </ul>

          <div className="mt-4 mb-4 flex flex-col items-center gap-1">
            <Image
              src="/assets/nexusWhite.png"
              alt="DeepLynx Nexus"
              height={20}
              width={150}
              className="w-full max-w-[7rem] h-auto"
            />
            <span className="text-xs font-bold text-base-200/50">v0.8.0</span>
          </div>
        </div>
      </aside>
    </div>
  );
};

export default SideMenu;