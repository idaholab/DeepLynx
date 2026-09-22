// src/app/(home)/components/LayoutShell.tsx
"use client";

import { useLanguage } from "@/app/contexts/Language";
import { useOrganizationSession } from "@/app/contexts/OrganizationSessionProvider";
import { useProjectSession } from "@/app/contexts/ProjectSessionProvider";
import { useSafeSession } from "@/app/hooks/useSafeSession";
import {
  fetchOrganizationLogo,
  getAllOrganizationsForUser,
} from "@/app/lib/client_service/organization_services.client";
import { getAllProjects } from "@/app/lib/client_service/projects_services.client";
import { getNexusScalarUrl } from "@/app/lib/api-version";
import { isRunHidden } from "@/app/lib/feature_flags";
import {
  AdjustmentsHorizontalIcon,
  ArrowRightStartOnRectangleIcon,
  Bars3Icon,
  BookOpenIcon,
  ChevronDownIcon,
  Cog6ToothIcon,
  CommandLineIcon,
  GlobeAmericasIcon,
  MagnifyingGlassIcon,
  PlayIcon,
  QuestionMarkCircleIcon,
  UserCircleIcon,
  UserGroupIcon,
  WrenchScrewdriverIcon,
} from "@heroicons/react/24/outline";
import { signOutTo } from "@/app/lib/auth/authClient";
import Image from "next/image";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useState, type ReactNode } from "react";
import { OrgAdminRoute, SysAdminRoute } from "../rbac/RBACComponents";
import { useRBAC } from "../rbac/useRBAC";
import { OrganizationResponseDto, ProjectResponseDto } from "../types/responseDTOs";
import AvatarCell from "./Avatar";
import { Banner } from "./Banner";
import SideMenu from "./SideMenu";
import TopBanner from "./VulnerabilityBanner";

const LayoutShell = ({ children }: { children: ReactNode }) => {
  const { t } = useLanguage();
  const router = useRouter();
  const pathname = usePathname();

  const isAuthDisabled =
    process.env.NEXT_PUBLIC_DISABLE_FRONTEND_AUTHENTICATION === "true";

  const { data: session } = useSafeSession();
  const { user } = useRBAC();
  const { organization, setOrganization } = useOrganizationSession();
  const { project, setProject, clearProject } = useProjectSession();

  const PROJECT_RENDER_LIMIT = 50;

  const [organizations, setOrganizations] = useState<OrganizationResponseDto[]>(
    [],
  );
  const [loadingOrgs, setLoadingOrgs] = useState(false);
  const [projects, setProjects] = useState<ProjectResponseDto[]>([]);
  const [loadingProjects, setLoadingProjects] = useState(false);
  const [projectSearchQuery, setProjectSearchQuery] = useState("");
  const filteredProjects = projectSearchQuery.trim()
    ? projects.filter((p) =>
        p.name.toLowerCase().includes(projectSearchQuery.trim().toLowerCase()),
      )
    : projects;
  const visibleProjects = filteredProjects.slice(0, PROJECT_RENDER_LIMIT);
  const hiddenProjectCount = filteredProjects.length - visibleProjects.length;
  const [isUserDropdownOpen, setIsUserDropdownOpen] = useState(false);
  const [isHeaderUserDropdownOpen, setIsHeaderUserDropdownOpen] = useState(false);
  const [isMobileNavOpen, setIsMobileNavOpen] = useState(false);
  const [orgLogoUrl, setOrgLogoUrl] = useState<string | null>(null);

  // Handle menu toggle
  const [isMenuCollapsed, setIsMenuCollapsed] = useState(false);
  const displayName = isAuthDisabled
    ? (user?.name ?? "")
    : (session?.user?.name ?? "");
  const displayEmail = isAuthDisabled
    ? (user?.email ?? "")
    : (session?.user?.email ?? "");

  // Fetch organizations for the switcher
  useEffect(() => {
    const fetchOrganizations = async () => {
      try {
        setLoadingOrgs(true);
        const { items: orgs } = await getAllOrganizationsForUser(true);
        setOrganizations(orgs);
      } catch (error) {
        console.error("Failed to fetch organizations:", error);
      } finally {
        setLoadingOrgs(false);
      }
    };

    fetchOrganizations();
  }, []);

  // Fetch projects for the current organization
  useEffect(() => {
    const fetchProjects = async () => {
      if (!organization?.organizationId) {
        setProjects([]);
        return;
      }
      try {
        setLoadingProjects(true);
        const { items } = await getAllProjects(
          organization.organizationId as number,
          true,
        );
        setProjects(items);
      } catch (error) {
        console.error("Failed to fetch projects:", error);
      } finally {
        setLoadingProjects(false);
      }
    };

    setProjectSearchQuery("");
    fetchProjects();
  }, [organization?.organizationId]);

  // Load organization logo
  useEffect(() => {
    const loadOrganizationLogo = async () => {
      if (!organization?.organizationId) {
        setOrgLogoUrl(null);
        return;
      }

      try {
        const { blobUrl } = await fetchOrganizationLogo(
          organization.organizationId as number,
        );

        setOrganization({
          ...organization,
          logoUrl: blobUrl!,
        });
      } catch (error) {
        console.error("Failed to load organization logo:", error);
        setOrgLogoUrl(null);
      }
    };

    loadOrganizationLogo();
  }, [organization?.organizationId]);

  useEffect(() => {
    setIsMobileNavOpen(false);
    setIsUserDropdownOpen(false);
    setIsHeaderUserDropdownOpen(false);
  }, [pathname]);

  const handleMenuToggle = (isCollapsed: boolean) => {
    setIsMenuCollapsed(isCollapsed);
  };

  const handleLogout = async () => {
    try {
      if (isAuthDisabled) {
        // If auth is disabled, just redirect to home
        router.push("/");
        return;
      }

      await signOutTo("/login/signin");
    } catch (error) {
      console.error("Logout error:", error);
    }
  };

  const handleOrganizationSwitch = (org: OrganizationResponseDto) => {
    clearProject();

    setOrganization({
      organizationId: org.id,
      organizationName: org.name,
      banner: org.banner ?? null,
      logoUrl: org.logoUrl,
      themeName: org.theme ?? "default",
    });

    router.push("/");
  };

  const handleProjectSwitch = (proj: ProjectResponseDto) => {
    setProject({
      projectId: proj.id,
      projectName: proj.name,
    });
    router.push(`/project/${proj.id}`);
  };

  const formatUserName = (fullName?: string | null): string => {
    if (!fullName) return "";

    const parts = fullName.trim().split(/\s+/);
    const firstName = parts[0] ?? "";
    const lastName = parts[parts.length - 1] ?? "";
    return [firstName, lastName].filter(Boolean).join(" ");
  };

  const getOrgInitials = (name?: string | null): string => {
    if (!name) return "";
    const parts = name.trim().split(/\s+/);
    const first = parts[0]?.[0] ?? "";
    const second = parts.length > 1 ? (parts[parts.length - 1]?.[0] ?? "") : "";
    return (first + second).toUpperCase();
  };

  const displayImage = session?.user?.image;

  // Context switcher shows project name if a project is active, otherwise org name.
  const switcherLabel = organization?.organizationName ?? "No Organization";

  return (
    <div className="flex flex-col min-h-screen bg-base-100 text-base-content">
      {/* Top Banner */}
      <TopBanner />
      {/* Header */}
      <header className="app-header text-neutral-content flex justify-between items-center gap-2 px-3 sm:px-4 py-1.5 z-50 fixed w-full top-6">
        {/* Logo + Context Switcher */}
        <div className="flex items-center gap-2 min-w-0">
          <button
            type="button"
            onClick={() => setIsMobileNavOpen((prev) => !prev)}
            className="btn btn-ghost btn-sm btn-circle lg:hidden shrink-0"
            aria-label="Toggle navigation"
          >
            <Bars3Icon className="size-6" />
          </button>

          {/* Organization switcher */}
          <div className="dropdown min-w-0 group relative z-0 focus-within:z-[110]">
            <div
              tabIndex={0}
              role="button"
              className="flex items-center gap-1 min-w-0 cursor-pointer py-1 px-1.5 rounded-lg border border-neutral-content/25 shadow-md shadow-black/30"
            >
              {organization?.logoUrl ? (
                <div className="avatar shrink-0">
                  <div className="w-8 h-8 rounded-md overflow-hidden bg-base-100 flex items-center justify-center relative">
                    <Image
                      src={organization.logoUrl}
                      alt={organization?.organizationName ?? "No Organization"}
                      fill
                      sizes="32px"
                      className="object-contain p-0.5"
                      onError={() => {
                        setOrganization({
                          ...organization,
                          logoUrl: undefined,
                        });
                      }}
                    />
                  </div>
                </div>
              ) : (
                <div className="shrink-0 w-8 h-8 rounded-md bg-base-300 flex items-center justify-center text-[11px] font-semibold text-base-content">
                  {getOrgInitials(organization?.organizationName) || (
                    <UserGroupIcon className="size-4 text-base-content" />
                  )}
                </div>
              )}
              <ChevronDownIcon className="size-4 shrink-0 transition-transform group-focus-within:rotate-180" />
            </div>
            <div
              tabIndex={0}
              className="nexus-switcher-menu dropdown-content pointer-events-none group-focus-within:pointer-events-auto bg-base-100 text-base-content rounded-box w-72 max-w-[90vw] h-96 max-h-[calc(100vh-6rem)] overflow-hidden shadow-xl border border-base-300 mt-2 flex flex-col"
            >
              {loadingOrgs ? (
                <div>
                  <div className="flex justify-center p-4">
                    <span className="loading loading-spinner loading-sm"></span>
                  </div>
                </div>
              ) : (
                <>
                  <div className="shrink-0 border-b border-base-300 bg-base-100 px-4 py-3">
                    <div className="flex items-center gap-2">
                      {organization?.logoUrl ? (
                        <div className="avatar shrink-0">
                          <div className="w-6 h-6 rounded-md overflow-hidden bg-base-100 flex items-center justify-center relative">
                            <Image
                              src={organization.logoUrl}
                              alt={
                                organization?.organizationName ??
                                "No Organization"
                              }
                              fill
                              sizes="24px"
                              className="object-contain p-0.5"
                              onError={() => {
                                setOrganization({
                                  ...organization,
                                  logoUrl: undefined,
                                });
                              }}
                            />
                          </div>
                        </div>
                      ) : (
                        <div className="w-6 h-6 rounded-md bg-base-300 flex items-center justify-center shrink-0 text-[9px] font-semibold text-base-content">
                          {getOrgInitials(organization?.organizationName) || (
                            <UserGroupIcon className="size-3" />
                          )}
                        </div>
                      )}
                      <span className="text-sm font-semibold text-base-content normal-case truncate">
                        {switcherLabel}
                      </span>
                    </div>
                    <div className="mt-2 text-xs font-semibold text-base-content/70">
                      {t.translations.SWITCH_ORGANIZATION}
                    </div>
                  </div>
                  <ul className="menu w-full min-w-0 min-h-0 flex-1 overflow-x-hidden overflow-y-auto overscroll-contain flex-nowrap px-2 py-1">
                    {organizations.map((org) => (
                      <li key={org.id} className="w-full block">
                        <a
                          onClick={() => handleOrganizationSwitch(org)}
                          className={`flex items-center gap-2 !w-full max-w-full ${
                            organization?.organizationId === org.id
                              ? "active bg-info/60"
                              : ""
                          }`}
                        >
                          <div className="min-w-0 flex-1 overflow-hidden">
                            <div className="font-medium truncate">
                              {org.name}
                            </div>
                            {org.description && (
                              <div className="text-xs opacity-70 truncate">
                                {org.description}
                              </div>
                            )}
                          </div>
                          {organization?.organizationId === org.id && (
                            <span className="badge badge-sm shrink-0 whitespace-nowrap !text-base-content">
                              {t.translations.CURRENT}
                            </span>
                          )}
                        </a>
                      </li>
                    ))}
                  </ul>
                  <div className="shrink-0 border-t border-base-300 bg-base-100 p-2">
                    <Link
                      href="/select-org"
                      className="flex items-center gap-2 rounded-lg px-4 py-2 text-sm hover:bg-base-200"
                    >
                      <UserGroupIcon className="size-5" />
                      {t.translations.VIEW_ALL_ORGANIZATIONS}
                    </Link>
                  </div>
                </>
              )}
            </div>
          </div>

          {/* Project switcher */}
          <div className="dropdown min-w-0 group relative z-0 focus-within:z-[110]">
            <div
              tabIndex={0}
              role="button"
              className="flex items-center gap-1.5 min-w-0 cursor-pointer py-1.5 px-3 rounded-lg border border-neutral-content/25 shadow-md shadow-black/30"
            >
              <span className="text-sm font-medium text-neutral-content truncate max-w-40">
                {project?.projectName ?? "Select Project"}
              </span>
              <ChevronDownIcon className="size-4 shrink-0 transition-transform group-focus-within:rotate-180" />
            </div>
            <div
              tabIndex={0}
              className="nexus-switcher-menu dropdown-content pointer-events-none group-focus-within:pointer-events-auto bg-base-100 text-base-content rounded-box z-[100] w-72 max-w-[90vw] max-h-96 overflow-hidden shadow-xl border border-base-300 mt-2 flex flex-col"
            >
              <div className="shrink-0 border-b border-base-300 bg-base-100 p-2">
                <div className="flex items-center gap-2 bg-base-200 rounded-lg px-2 py-1.5">
                  <MagnifyingGlassIcon className="size-4 shrink-0 text-base-content/60" />
                  <input
                    type="text"
                    value={projectSearchQuery}
                    onChange={(e) => setProjectSearchQuery(e.target.value)}
                    onClick={(e) => e.stopPropagation()}
                    placeholder="Search projects..."
                    className="bg-transparent border-none outline-none text-sm w-full text-base-content placeholder:text-base-content/50"
                  />
                </div>
              </div>
              <ul className="menu w-full min-h-0 flex-1 overflow-y-auto flex-nowrap px-2 py-1">
                {loadingProjects ? (
                  <li>
                    <div className="flex justify-center p-4">
                      <span className="loading loading-spinner loading-sm"></span>
                    </div>
                  </li>
                ) : filteredProjects.length === 0 ? (
                  <li className="menu-title">
                    <span className="text-base-content/70">
                      {projects.length === 0
                        ? "No projects in this organization"
                        : "No projects match your search"}
                    </span>
                  </li>
                ) : (
                  <>
                    {visibleProjects.map((proj) => (
                      <li key={proj.id} className="w-full block">
                        <a
                          onClick={() => handleProjectSwitch(proj)}
                          className={`flex items-center gap-2 !w-full max-w-full ${
                            project?.projectId === proj.id
                              ? "active bg-info/60"
                              : ""
                          }`}
                        >
                          <div className="min-w-0 flex-1 overflow-hidden">
                            <div className="font-medium truncate">
                              {proj.name}
                            </div>
                          </div>
                          {project?.projectId === proj.id && (
                            <span className="badge badge-sm shrink-0 whitespace-nowrap !text-base-content">
                              {t.translations.CURRENT}
                            </span>
                          )}
                        </a>
                      </li>
                    ))}
                    {hiddenProjectCount > 0 && (
                      <li className="menu-title justify-center">
                        <span className="text-xs text-base-content/50">
                          +{hiddenProjectCount} more — refine your search
                        </span>
                      </li>
                    )}
                  </>
                )}
              </ul>
            </div>
          </div>
        </div>

        <div className="flex items-center shrink-0">
          {/* User avatar + dropdown */}
          <div className="relative">
            <button
              type="button"
              className="cursor-pointer flex items-center justify-center shrink-0 rounded-full overflow-hidden shadow-md shadow-black/30"
              style={{ width: 42, height: 42 }}
              onClick={() => setIsHeaderUserDropdownOpen((open) => !open)}
              aria-label="User menu"
            >
              <AvatarCell
                image={displayImage ?? undefined}
                name={displayName}
                size={48}
              />
            </button>
            {isHeaderUserDropdownOpen && (
              <>
                <div
                  className="fixed inset-0 z-[100]"
                  onClick={() => setIsHeaderUserDropdownOpen(false)}
                />
                <ul className="menu bg-base-100 text-base-content rounded-box w-auto min-w-52 max-w-[90vw] p-2 shadow-xl border border-base-300 absolute right-0 top-full mt-2 z-[101]">
                  <li>
                    <div className="flex bg-base-100">
                      <AvatarCell
                        image={displayImage ?? undefined}
                        name={displayName}
                        size={20}
                      />
                      <div className="flex-1 min-w-0">
                        <h1 className="font-bold text-lg text-base-content">
                          {formatUserName(displayName)}
                        </h1>
                        <p className="text-base-content/70 text-sm">
                          {displayEmail}
                        </p>
                      </div>
                    </div>
                  </li>
                  <li className="mt-2">
                    <Link
                      href="/settings"
                      className="text-base-content hover:bg-base-200"
                    >
                      <Cog6ToothIcon className="size-6" />
                      {t.translations.SETTINGS}
                    </Link>
                  </li>
                  <SysAdminRoute>
                    <li>
                      <Link
                        href="/site_management"
                        prefetch={false}
                        className="text-base-content hover:bg-base-200"
                      >
                        <WrenchScrewdriverIcon className="size-6" />
                        {t.translations.SITE_MANAGEMENT}
                      </Link>
                    </li>
                  </SysAdminRoute>
                  <li>
                    <button
                      className="text-base-content hover:bg-base-200"
                      onClick={() => {
                        setIsHeaderUserDropdownOpen(false);
                        handleLogout();
                      }}
                    >
                      <ArrowRightStartOnRectangleIcon className="size-6" />
                      {t.translations.LOGOUT}
                    </button>
                  </li>
                </ul>
              </>
            )}
          </div>
        </div>
      </header>
      {/* Page Content */}
      <div className="flex min-h-[calc(100vh-1.5rem)] z-0 mt-6 w-full overflow-x-auto">
        {isMobileNavOpen && (
          <button
            type="button"
            className="fixed inset-0 bg-black/40 z-30 lg:hidden"
            onClick={() => setIsMobileNavOpen(false)}
            aria-label="Close navigation overlay"
          />
        )}
        {/* Side Menu */}
        <div
          className={`fixed top-20 bottom-0 hidden lg:flex ${
            isUserDropdownOpen ? "z-[70]" : "z-[55]"
          }`}
        >
          <aside
            className={
              "h-full shadow-xl w-18 app-header-inverted text-primary-content p-4 transition-all duration-300 flex flex-col"
            }
          >
            <ul className="mt-20 flex-grow">
              <li>
                <Link href={"/"} onClick={clearProject}>
                  <GlobeAmericasIcon className="size-10" />
                </Link>
              </li>
              <li className="mt-5">
                <Link href="/data_catalog/all_records">
                  <BookOpenIcon className="size-10" />
                </Link>
              </li>
              {!isRunHidden() && (
                <li className="mt-5">
                  <Link href="/run">
                    <PlayIcon className="size-10" />
                  </Link>
                </li>
              )}
              <OrgAdminRoute>
                <li className="mt-5">
                  <Link
                    href="/organization_management"
                    aria-label="Organization Settings"
                  >
                    <AdjustmentsHorizontalIcon className="size-10" />
                  </Link>
                </li>
              </OrgAdminRoute>
            </ul>

            {/* Bottom section */}
            <ul className="mt-auto">
              <li className="mt-5">
                <SysAdminRoute>
                  <Link
                    href={"/site_management"}
                    prefetch={false}
                    aria-label="Admin Settings"
                  >
                    <Cog6ToothIcon className="size-10" />
                  </Link>
                </SysAdminRoute>
              </li>
              <li className="mt-5 id-tooltip group relative">
                <Link
                  target="_blank"
                  href={getNexusScalarUrl(
                    process.env.NEXT_PUBLIC_API_URL ?? "",
                  )}
                  prefetch={false}
                >
                  <CommandLineIcon className="size-10" />
                </Link>
                <div
                  role="tooltip"
                  className="invisible opacity-0 group-hover:visible group-hover:opacity-100 transition-opacity duration-150 absolute left-full top-1/2 -translate-y-1/2 ml-3 z-[60] bg-base-100 text-base-content rounded-box border border-base-300 shadow-xl p-4 min-w-[22rem] pointer-events-none"
                >
                  <p className="text-xs text-base-content/70 mb-3 leading-snug">
                    {t.translations.API_ID_TOOLTIP_DESCRIPTION}
                  </p>
                  <div className="flex flex-col gap-2">
                    <div className="flex items-baseline justify-between gap-3">
                      <span className="text-xs font-semibold text-base-content/70 uppercase tracking-wide whitespace-nowrap">
                        {t.translations.ORGANIZATION_ID}
                      </span>
                      <span className="text-sm font-mono text-base-content break-all text-right">
                        {organization?.organizationId ?? "—"}
                      </span>
                    </div>
                    <div className="divider my-0"></div>
                    <div className="flex items-baseline justify-between gap-3">
                      <span className="text-xs font-semibold text-base-content/70 uppercase tracking-wide whitespace-nowrap">
                        {t.translations.PROJECT_ID}
                      </span>
                      <span className="text-sm font-mono text-base-content break-all text-right">
                        {project?.projectId ?? "—"}
                      </span>
                    </div>
                  </div>
                </div>
              </li>
              <li className="mt-5">
                <div className="relative flex justify-center">
                  <button
                    type="button"
                    className="cursor-pointer"
                    onClick={() => setIsUserDropdownOpen((open) => !open)}
                  >
                    <UserCircleIcon className="size-10" />
                  </button>
                  {isUserDropdownOpen && (
                    <>
                      <div
                        className="fixed inset-0 z-[100]"
                        onClick={() => setIsUserDropdownOpen(false)}
                      />
                      <ul className="menu bg-base-100 text-base-content rounded-box w-auto min-w-52 max-w-[90vw] p-2 shadow-xl border border-base-300 fixed right-4 lg:right-auto lg:left-20 bottom-4 z-[101]">
                        <li>
                          <div className="flex bg-base-100">
                            <AvatarCell
                              image={displayImage ?? undefined}
                              name={displayName}
                              size={20}
                            />
                            <div className="flex-1 min-w-0">
                              <h1 className="font-bold text-lg text-base-content">
                                {formatUserName(displayName)}
                              </h1>
                              <p className="text-base-content/70 text-sm">
                                {displayEmail}
                              </p>
                            </div>
                          </div>
                        </li>
                        <li className="mt-2">
                          <Link
                            href="/settings"
                            className="text-base-content hover:bg-base-200"
                          >
                            <Cog6ToothIcon className="size-6" />
                            {t.translations.SETTINGS}
                          </Link>
                        </li>
                        <li>
                          <button
                            className="text-base-content hover:bg-base-200"
                            onClick={() => {
                              setIsUserDropdownOpen(false);
                              handleLogout();
                            }}
                          >
                            <ArrowRightStartOnRectangleIcon className="size-6" />
                            {t.translations.LOGOUT}
                          </button>
                        </li>
                      </ul>
                    </>
                  )}
                </div>
              </li>
              <li className="mt-5 mb-16">
                <Link href={process.env.NEXT_PUBLIC_DOCS_PATH ?? "/docs"}>
                  <QuestionMarkCircleIcon className="size-10" />
                </Link>
              </li>
              <span className="text-xs font-bold text-base-200/50">v0.8.0</span>
            </ul>
          </aside>
        </div>
        <SideMenu
          onToggle={handleMenuToggle}
          mobileOpen={isMobileNavOpen}
          onMobileClose={() => setIsMobileNavOpen(false)}
        />
        <main
          className={`transition-all duration-300 min-w-[750px] flex-1 w-full pt-20 ml-0 ${
            isMenuCollapsed ? "lg:ml-40" : "lg:ml-82"
          }`}
        >
          {/* Organization Banner */}
          <div className="sticky top-25 z-20">
            <Banner />
          </div>

          {/* Page Content */}
          {children}
        </main>
      </div>
    </div>
  );
};

export default LayoutShell;
