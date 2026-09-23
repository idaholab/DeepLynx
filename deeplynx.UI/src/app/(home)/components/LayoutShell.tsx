// src/app/(home)/components/LayoutShell.tsx
"use client";

import { useLanguage } from "@/app/contexts/Language";
import { useOrganizationSession } from "@/app/contexts/OrganizationSessionProvider";
import { useProjectSession } from "@/app/contexts/ProjectSessionProvider";
import { useSafeSession } from "@/app/hooks/useSafeSession";
import { getAllOrganizationsForUser } from "@/app/lib/client_service/organization_services.client";
import { getAllProjects } from "@/app/lib/client_service/projects_services.client";
import { getNexusScalarUrl } from "@/app/lib/api-version";
import {
  AdjustmentsHorizontalIcon,
  ArrowRightStartOnRectangleIcon,
  Bars3Icon,
  ChevronDownIcon,
  Cog6ToothIcon,
  CommandLineIcon,
  DocumentTextIcon,
  MagnifyingGlassIcon,
  UserGroupIcon,
  WrenchScrewdriverIcon,
} from "@heroicons/react/24/outline";
import { signOutTo } from "@/app/lib/auth/authClient";
import Image from "next/image";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useCallback, useEffect, useState, type ReactNode } from "react";
import { OrgAdminRoute, SysAdminRoute } from "../rbac/RBACComponents";
import { useRBAC } from "../rbac/useRBAC";
import { OrganizationResponseDto, ProjectResponseDto } from "../types/responseDTOs";
import AvatarCell from "./Avatar";
import { Banner } from "./Banner";
import OrganizationSwitcher from "./OrganizationSwitcher";
import SideMenu from "./SideMenu";
import TopBanner from "./VulnerabilityBanner";

const formatUserName = (fullName?: string | null): string => {
  if (!fullName) return "";
  const parts = fullName.trim().split(/\s+/);
  const firstName = parts[0] ?? "";
  const lastName = parts[parts.length - 1] ?? "";
  return [firstName, lastName].filter(Boolean).join(" ");
};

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

  const [isHeaderUserDropdownOpen, setIsHeaderUserDropdownOpen] = useState(false);
  const [isMobileNavOpen, setIsMobileNavOpen] = useState(false);

  // Handle menu toggle
  const [isMenuCollapsed, setIsMenuCollapsed] = useState(false);
  const displayName = isAuthDisabled
    ? (user?.name ?? "")
    : (session?.user?.name ?? "");
  const displayEmail = isAuthDisabled
    ? (user?.email ?? "")
    : (session?.user?.email ?? "");
  const displayImage = session?.user?.image;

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
    let cancelled = false;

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
        if (!cancelled) setProjects(items);
      } catch (error) {
        if (!cancelled) console.error("Failed to fetch projects:", error);
      } finally {
        if (!cancelled) setLoadingProjects(false);
      }
    };

    setProjectSearchQuery("");
    fetchProjects();

    return () => {
      cancelled = true;
    };
  }, [organization?.organizationId]);

  useEffect(() => {
    setIsMobileNavOpen(false);
    setIsHeaderUserDropdownOpen(false);
  }, [pathname]);

  const handleMenuToggle = (isCollapsed: boolean) => {
    setIsMenuCollapsed(isCollapsed);
  };

  const handleLogout = useCallback(async () => {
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
  }, [isAuthDisabled, router]);

  const handleOrganizationSwitch = useCallback(
    (org: OrganizationResponseDto) => {
      clearProject();

      setOrganization({
        organizationId: org.id,
        organizationName: org.name,
        banner: org.banner ?? null,
        logoUrl: org.logoUrl,
        themeName: org.theme ?? "default",
      });

      router.push("/");
    },
    [clearProject, setOrganization, router],
  );

  const handleProjectSwitch = useCallback(
    (proj: ProjectResponseDto) => {
      setProject({
        projectId: proj.id,
        projectName: proj.name,
      });
      router.push(`/project/${proj.id}`);
    },
    [setProject, router],
  );

  const handleLogoError = useCallback(() => {
    if (!organization) return;
    setOrganization({
      ...organization,
      logoUrl: undefined, // Clear the logo URL in the context
    });
  }, [organization, setOrganization]);

  // Highlight the primary nav item matching the current route. Mirrors
  // SideMenu's getItemClass so both panels read the same way.
  const primaryNavClass = (targetPath: string) => {
    const isSelected =
      targetPath === "/" ? pathname === "/" : pathname?.startsWith(targetPath);

    return [
      "flex items-center py-1.5 px-2 text-[12px] transition",
      isSelected ? "bg-info/30" : "hover:bg-info/30",
    ].join(" ");
  };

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
          <OrganizationSwitcher
            t={t}
            organization={organization}
            organizations={organizations}
            loadingOrgs={loadingOrgs}
            onLogoError={handleLogoError}
            onSwitch={handleOrganizationSwitch}
          />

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
        <div className="fixed top-19 bottom-0 hidden lg:flex z-[55]">
          <aside
            className={
              "h-full border-r border-white/10 w-40 app-header-inverted text-primary-content py-4 transition-all duration-300 flex flex-col"
            }
          >
            <nav className="flex-grow overflow-y-auto min-h-0">
              {/* Organization */}
              <h2 className="px-2 text-[11px] uppercase text-primary-content/60">
                {t.translations.ORGANIZATION}
              </h2>
              <ul className="mt-1 space-y-1">
                <li>
                  <Link
                    href={"/"}
                    onClick={clearProject}
                    className={primaryNavClass("/")}
                  >
                    <UserGroupIcon className="size-4" />
                    <p className="ml-1.5">{t.translations.DASHBOARD}</p>
                  </Link>
                </li>
                <OrgAdminRoute>
                  <li>
                    <Link
                      href="/organization_management"
                      className={primaryNavClass("/organization_management")}
                    >
                      <AdjustmentsHorizontalIcon className="size-4" />
                      <p className="ml-1.5">{t.translations.MANAGEMENT}</p>
                    </Link>
                  </li>
                </OrgAdminRoute>
              </ul>

              <div className="my-3 border-t border-white/10" />

              {/* Data */}
              <h2 className="px-2 text-[11px] uppercase text-primary-content/60">
                {t.translations.DATA}
              </h2>
              <ul className="mt-1 space-y-1">
                <li>
                  <Link
                    href="/data_catalog/all_records"
                    className={primaryNavClass("/data_catalog/all_records")}
                  >
                    <MagnifyingGlassIcon className="size-4" />
                    <p className="ml-1.5">{t.translations.SEARCH}</p>
                  </Link>
                </li>
              </ul>
            </nav>

            {/* Bottom section */}
            <div className="mt-auto">
              <div className="mb-3 border-t border-white/10" />
              <ul className="flex gap-1 px-1">
                <li className="id-tooltip group relative flex-1">
                  <Link
                    target="_blank"
                    href={getNexusScalarUrl(
                      process.env.NEXT_PUBLIC_API_URL ?? "",
                    )}
                    prefetch={false}
                    className="flex items-center justify-center w-full gap-1 py-1.5 px-1 rounded text-[13px] transition hover:bg-info/30"
                  >
                    <CommandLineIcon className="size-5" />
                    <p>{t.translations.API}</p>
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

              {/* Branding */}
              <div className="mt-4 mb-4 flex flex-col items-center gap-1">
                <Image
                  src="/assets/nexusWhite.png"
                  alt="DeepLynx Nexus"
                  height={20}
                  width={150}
                  className="w-full max-w-[7rem] h-auto"
                />
                <span className="text-xs font-bold text-base-200/50">
                  v0.8.0
                </span>
              </div>
            </div>
          </aside>
        </div>
        <SideMenu
          onToggle={handleMenuToggle}
          mobileOpen={isMobileNavOpen}
          onMobileClose={() => setIsMobileNavOpen(false)}
        />
        <main
          className={`transition-all duration-300 min-w-[750px] flex-1 w-full pt-20 ml-0 ${
            isMenuCollapsed ? "lg:ml-62" : "lg:ml-104"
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
