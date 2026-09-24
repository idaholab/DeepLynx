// src/app/(home)/components/SideMenu.tsx
"use client";

import React from "react";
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
    // On org portal, disable anything not explicitly allowed
    if (isOrgPortalRoute && !orgAllowedPaths.includes(targetPath)) return true;

    // Upload is disabled when the organization has file transfer disabled
    if (targetPath === "/upload_center" && organization?.disableFileTransfer)
      return true;

    return false;
  };

  const getItemClass = (targetPath: string) => {
    const isSelected =
      targetPath === "/" ? pathname === "/" : pathname === targetPath;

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
                    <p className="ml-1.5">{t.translations.UPLOAD}</p>
                  </Link>
                </li>

                <li>
                  <Link
                    href="/record_collections"
                    onClick={(e) => handleItemClick("/record_collections", e)}
                    className={getItemClass("/record_collections")}
                  >
                    <DocumentDuplicateIcon className="size-4" />
                    <p className="ml-1.5">{t.translations.RECORD_COLLECTIONS}</p>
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
                        <ChatBubbleLeftEllipsisIcon className="size-4" />
                        <p className="ml-1.5">{t.translations.AI_CHAT}</p>
                      </Link>
                    </li>

                    <li>
                      <Link
                        href="/lattice/decisions"
                        onClick={(e) => handleItemClick("/lattice/decisions", e)}
                        className={getItemClass("/lattice/decisions")}
                      >
                        <ShareIcon className="size-4" />
                        <p className="ml-1.5">{t.translations.KNOWLEDGE_GRAPH}</p>
                      </Link>
                    </li>
                  </>
                )}

                <li>
                  <Link
                    href="/data_schema/"
                    onClick={(e) => handleItemClick("/data_schema/", e)}
                    className={getItemClass("/data_schema/")}
                  >
                    <TableCellsIcon className="size-4" />
                    <p className="ml-1.5">{t.translations.CLASSES_AND_RELATIONSHIPS}</p>
                  </Link>
                </li>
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