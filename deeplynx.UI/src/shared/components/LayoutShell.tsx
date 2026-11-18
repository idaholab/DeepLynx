// src/shared/components/LayoutShell.tsx
"use client";

import { useLanguage } from "@/core/providers/Language";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import { useSafeSession } from "@/core/auth/useSafeSession";
import { getAllOrganizationsForUser } from "@/shared/api/organizationServices";
import { getAllProjects } from "@/shared/api/projectsServices";
import {
  ArrowRightStartOnRectangleIcon,
  Bars3Icon,
  ChevronDownIcon,
  Cog6ToothIcon,
  MagnifyingGlassIcon,
  WrenchScrewdriverIcon,
} from "@heroicons/react/24/outline";
import { signOutTo } from "@/core/auth/authClient";
import { paths } from "@/core/router/paths";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useCallback, useEffect, useState, type ReactNode } from "react";
import { SysAdminRoute } from "@/shared/rbac/RBACComponents";
import { useRBAC } from "@/shared/rbac/useRBAC";
import { OrganizationResponseDto, ProjectResponseDto } from "@/shared/types/responseDTOs";
import AvatarCell from "./Avatar";
import { Banner } from "./Banner";
import OrganizationSwitcher from "./OrganizationSwitcher";
import SideMenu from "./SideMenu";
import TopBanner from "./VulnerabilityBanner";
import { useProjectChangeHighlight } from "@/shared/hooks/useProjectChangeHighlight";
import { interpolate } from "@/shared/utils/interpolate";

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
  const { project, setProject, clearProject, hasLoaded: hasLoadedProject } = useProjectSession();
  // Bumps whenever the selected project changes (including indirectly, e.g.
  // opening a record from another project), to highlight the switcher below.
  const projectChangeCount = useProjectChangeHighlight(project?.projectId, hasLoadedProject);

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
      if (String(org.id) === String(organization?.organizationId)) return; // already selected — no-op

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
    [organization?.organizationId, clearProject, setOrganization, router],
  );

  const handleProjectSwitch = useCallback(
    (proj: ProjectResponseDto) => {
      setProject({
        projectId: proj.id,
        projectName: proj.name,
      });
      router.push(paths.project({ orgId: organization?.organizationId ?? "", projectId: proj.id }));
    },
    [setProject, router, organization?.organizationId],
  );

  const handleLogoError = useCallback(() => {
    if (!organization) return;
    setOrganization({
      ...organization,
      logoUrl: undefined, // Clear the logo URL in the context
    });
  }, [organization, setOrganization]);

  return (
    <div className="flex flex-col min-h-screen bg-base-100 text-base-content">
      {/* Top Banner */}
      <TopBanner />
      {/* Header */}
      <header className="app-header text-neutral-content flex justify-between items-center gap-2 px-3 sm:px-4 py-1.5 z-50 fixed w-full top-6 h-14">
        {/* Screen-reader announcement of a project switch (the visual cue is the
            switcher highlight). Empty until the first change. */}
        <span className="sr-only" role="status" aria-live="polite">
          {projectChangeCount > 0 && project
            ? interpolate(t.translations.SWITCHED_TO_PROJECT, { name: project.projectName })
            : ""}
        </span>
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
                data-testid="project-select-header"
                className="relative flex items-center gap-1.5 min-w-0 cursor-pointer py-1.5 px-3 rounded-lg border border-neutral-content/25 shadow-md shadow-black/30"
              >
                {projectChangeCount > 0 && (
                  // Re-keyed on every change so the animation restarts.
                  <span
                    key={projectChangeCount}
                    aria-hidden="true"
                    data-testid="project-switch-highlight"
                    className="project-switch-highlight pointer-events-none absolute inset-0 rounded-lg"
                  />
                )}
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
                  {visibleProjects.map((proj) => {
                    const isCurrent =
                      project?.projectId != null &&
                      String(project.projectId) === String(proj.id);

                    return (
                      <li key={proj.id} className="w-full block">
                        <a
                          data-testid="project-switcher-option"
                          data-project-id={proj.id}
                          data-current={isCurrent}
                          onClick={() => handleProjectSwitch(proj)}
                          className={`flex items-center gap-2 !w-full max-w-full ${
                            isCurrent ? "active bg-info/60" : ""
                          }`}
                        >
                          <div className="min-w-0 flex-1 overflow-hidden">
                            <div className="font-medium truncate">{proj.name}</div>
                          </div>
                          {isCurrent && (
                            <span
                              data-testid="project-switcher-current-badge"
                              className="badge badge-sm shrink-0 whitespace-nowrap !text-base-content"
                            >
                              {t.translations.CURRENT}
                            </span>
                          )}
                        </a>
                      </li>
                    );
                  })}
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
        <SideMenu
          mobileOpen={isMobileNavOpen}
          onMobileClose={() => setIsMobileNavOpen(false)}
        />
        <main
          className="transition-all duration-300 min-w-[750px] flex-1 w-full pt-20 ml-0 lg:ml-40"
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
