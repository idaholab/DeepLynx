// src/shared/components/SideMenu.tsx
"use client";

import React from "react";
import Image from "next/image";
import Link from "next/link";
import { usePathname, useParams, useRouter } from "next/navigation";
import { isInsightHidden } from "@/shared/lib/featureFlags";
import { useLanguage } from "@/core/providers/Language";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import { getNexusScalarUrl } from "@/shared/lib/apiVersion";
import { OrgAdminRoute, ProjectAdminRoute } from "@/shared/rbac/RBACComponents";
import { paths } from "@/core/router/paths";
import { isProjectOptionalRoute } from "@/core/router/projectOptionalRoutes";

import {
  AdjustmentsHorizontalIcon,
  ArrowUpTrayIcon,
  ChatBubbleLeftEllipsisIcon,
  CommandLineIcon,
  CubeTransparentIcon,
  DocumentDuplicateIcon,
  DocumentTextIcon,
  HomeIcon,
  MagnifyingGlassIcon,
  ShareIcon,
  SquaresPlusIcon,
  TableCellsIcon,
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
  const params = useParams<{ orgId?: string; projectId?: string }>();

  const { project, clearProject } = useProjectSession();
  const { organization } = useOrganizationSession();

  // Prefer the URL param — it's authoritative the instant navigation
  // happens, whereas the session contexts update a render behind (they're
  // fed by an effect keyed on the same param).
  const orgId = params.orgId ?? organization?.organizationId ?? "";
  const projectId = params.projectId ?? project?.projectId ?? "";
  // Search and Query Builder are org-level URLs but keep the selected project
  // (see projectOptionalRoutes.ts), so its pages stay in the menu there. The
  // orgId check mirrors ProjectSessionProvider and covers the render before
  // it reconciles a project left over from another org.
  const keepsProject =
    !!project &&
    isProjectOptionalRoute(pathname) &&
    project.orgId != null &&
    String(project.orgId) === String(orgId);
  const hasActiveProject = !!params.projectId || keepsProject;

  // With a project selected, Search opens filtered to it (the user can widen
  // the scope from the page's project dropdown); without one it searches all
  // projects. The highlight still keys off the bare path.
  const searchPath = paths.allRecords({ orgId });
  const searchHref =
    hasActiveProject && projectId
      ? `${searchPath}?${new URLSearchParams({ fromProject: String(projectId) })}`
      : searchPath;

  /* -------------------------- Derived / Helpers --------------------------- */
  const handleItemClick = (
    item: string,
    event: React.MouseEvent<HTMLElement>,
  ) => {
    if (isDisabled(item)) {
      event.preventDefault();
      return;
    }

    event.preventDefault();
    router.push(item);
    onMobileClose?.();
  };

  const isDisabled = (targetPath: string) => {
    // Upload is disabled when the organization has file transfer disabled
    if (
      targetPath === paths.uploadCenter({ orgId, projectId }) &&
      organization?.disableFileTransfer
    )
      return true;

    return false;
  };

  const getItemClass = (targetPath: string) => {
    const isSelected = pathname === targetPath;

    return [
      "flex items-center py-1.5 px-2 text-[13px] rounded transition",
      isSelected ? "bg-info/30" : "hover:bg-info/30",
      isDisabled(targetPath)
        ? "pointer-events-none opacity-50 cursor-not-allowed"
        : "",
    ].join(" ");
  };

  const SectionHeader = ({ label }: { label: string }) => (
    <h2 className="px-2 mt-4 text-[12px] uppercase text-primary-content/60">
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
      <aside className="h-full border-r border-white/10 w-[281px] lg:w-[185px] app-header-inverted text-primary-content py-4 transition-all duration-300 flex flex-col overflow-y-auto">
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
                data-testid="nav-org-dashboard"
                href={paths.organizationDashboard({ orgId })}
                onClick={(e) => {
                  clearProject();
                  handleItemClick(paths.organizationDashboard({ orgId }), e);
                }}
                className={getItemClass(paths.organizationDashboard({ orgId }))}
              >
                <UserGroupIcon className="size-4" />
                <p
                  className="ml-1.5">{t.translations.DASHBOARD}
                </p>
              </Link>
            </li>
            <OrgAdminRoute>
              <li>
                <Link
                  href={paths.organizationManagement({ orgId })}
                  onClick={(e) => handleItemClick(paths.organizationManagement({ orgId }), e)}
                  className={getItemClass(paths.organizationManagement({ orgId }))}
                >
                  <AdjustmentsHorizontalIcon className="size-4" />
                  <p
                    data-testid="nav-organization-management"
                    className="ml-1.5">{t.translations.MANAGEMENT}
                  </p>
                </Link>
              </li>
            </OrgAdminRoute>
          </ul>

          {/* -------------------------------- DATA -------------------------------- */}
          <SectionHeader label={t.translations.DATA} />
          <ul className="mt-1 space-y-1">
            <li>
              <Link
                href={searchHref}
                onClick={(e) => handleItemClick(searchHref, e)}
                className={getItemClass(searchPath)}
              >
                <MagnifyingGlassIcon className="size-4" />
                <p className="ml-1.5">{t.translations.SEARCH}</p>
              </Link>
            </li>

            {hasActiveProject && (
              <>
                <li>
                  <Link
                    data-testid="nav-upload-center"
                    href={paths.uploadCenter({ orgId, projectId })}
                    onClick={(e) => handleItemClick(paths.uploadCenter({ orgId, projectId }), e)}
                    className={getItemClass(paths.uploadCenter({ orgId, projectId }))}
                  >
                    <ArrowUpTrayIcon className="size-4" />
                    <p className="ml-1.5">{t.translations.UPLOAD}</p>
                  </Link>
                </li>

                <li>
                  <Link
                    href={paths.recordCollections({ orgId, projectId })}
                    onClick={(e) => handleItemClick(paths.recordCollections({ orgId, projectId }), e)}
                    className={getItemClass(paths.recordCollections({ orgId, projectId }))}
                  >
                    <DocumentDuplicateIcon className="size-4" />
                    <p className="ml-1.5">{t.translations.RECORD_COLLECTIONS}</p>
                  </Link>
                </li>

                {!isInsightHidden() && (
                  <>
                    <li>
                      <Link
                        href={paths.projectInsight({ orgId, projectId })}
                        onClick={(e) => handleItemClick(paths.projectInsight({ orgId, projectId }), e)}
                        className={getItemClass(paths.projectInsight({ orgId, projectId }))}
                      >
                        <ChatBubbleLeftEllipsisIcon className="size-4" />
                        <p className="ml-1.5">{t.translations.AI_CHAT}</p>
                      </Link>
                    </li>

                    <li>
                      <Link
                        href={paths.latticeDecisions({ orgId, projectId })}
                        onClick={(e) => handleItemClick(paths.latticeDecisions({ orgId, projectId }), e)}
                        className={getItemClass(paths.latticeDecisions({ orgId, projectId }))}
                      >
                        <ShareIcon className="size-4" />
                        <p className="ml-1.5">{t.translations.KNOWLEDGE_GRAPH}</p>
                      </Link>
                    </li>
                  </>
                )}

                <li>
                  <Link
                    href={paths.dataSchema({ orgId, projectId })}
                    onClick={(e) => handleItemClick(paths.dataSchema({ orgId, projectId }), e)}
                    className={getItemClass(paths.dataSchema({ orgId, projectId }))}
                  >
                    <TableCellsIcon className="size-4" />
                    <p className="ml-1.5">{t.translations.CLASSES_AND_RELATIONSHIPS}</p>
                  </Link>
                </li>
              </>
            )}
          </ul>

          {/* ------------------------------ PROJECT ------------------------------ */}
          {hasActiveProject && (
            <>
              <SectionHeader label="PROJECT" />
              <ul className="mt-1 space-y-1">
                <li>
                  <Link
                    data-testid="nav-project-dashboard"
                    href={paths.project({ orgId, projectId })}
                    prefetch={false}
                    onClick={(e) => handleItemClick(paths.project({ orgId, projectId }), e)}
                    className={getItemClass(paths.project({ orgId, projectId }))}
                  >
                    <HomeIcon className="size-4" />
                    <p
                      className="ml-1.5">{t.translations.DASHBOARD}
                    </p>
                  </Link>
                </li>

                <ProjectAdminRoute>
                  <li>
                    <Link
                      aria-label="Project Management"
                      data-testid="nav-project-management"
                      href={paths.projectManagement({ orgId, projectId })}
                      onClick={(e) =>
                        handleItemClick(paths.projectManagement({ orgId, projectId }), e)
                      }
                      className={getItemClass(paths.projectManagement({ orgId, projectId }))}
                    >
                      <SquaresPlusIcon className="size-4" />
                      <p className="ml-1.5">{t.translations.MANAGEMENT}</p>
                    </Link>
                  </li>
                </ProjectAdminRoute>
              </ul>

              {/* -------------------------------- TOOLS -------------------------------- */}
              <SectionHeader label="TOOLS" />
              <ul className="mt-1 space-y-1">
                <li>
                  <a
                    href={process.env.NEXT_PUBLIC_VISUALIZE_URL ?? "#"}
                    target="_blank"
                    rel="noopener noreferrer"
                    className="flex items-center py-1.5 px-2 text-[12px] rounded transition hover:bg-info/30"
                  >
                    <CubeTransparentIcon className="size-4" />
                    <p className="ml-1.5">{t.translations.VISUALIZE}</p>
                  </a>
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
              <a
                href={process.env.NEXT_PUBLIC_DOCS_PATH ?? "/docs"}
                target="_blank"
                className="flex items-center justify-center w-full gap-1 py-1.5 px-1 rounded text-[13px] transition hover:bg-info/30"
              >
                <DocumentTextIcon className="size-5" />
                <p>{t.translations.WIKI}</p>
              </a>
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
            <span className="text-xs font-bold text-primary-content/50">v0.9.0</span>
          </div>
        </div>
      </aside>
    </div>
  );
};

export default SideMenu;