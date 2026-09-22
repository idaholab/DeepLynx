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
import { getNexusScalarUrl } from "@/app/lib/api-version";
import {
  AdjustmentsHorizontalIcon,
  ArrowRightStartOnRectangleIcon,
  Bars3Icon,
  ChevronDownIcon,
  ChevronUpIcon,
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
import { useEffect, useState, type ReactNode } from "react";
import { OrgAdminRoute, SysAdminRoute } from "../rbac/RBACComponents";
import { useRBAC } from "../rbac/useRBAC";
import { OrganizationResponseDto } from "../types/responseDTOs";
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
  const { project, clearProject } = useProjectSession();

  const [organizations, setOrganizations] = useState<OrganizationResponseDto[]>(
    [],
  );
  const [loadingOrgs, setLoadingOrgs] = useState(false);
  const [isMobileNavOpen, setIsMobileNavOpen] = useState(false);
  const [orgLogoUrl, setOrgLogoUrl] = useState<string | null>(null);
  const [isOpen, setIsOpen] = useState(false);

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

  const formatUserName = (fullName?: string | null): string => {
    if (!fullName) return "";

    const parts = fullName.trim().split(/\s+/);
    const firstName = parts[0] ?? "";
    const lastName = parts[parts.length - 1] ?? "";
    return [firstName, lastName].filter(Boolean).join(" ");
  };

  const displayImage = session?.user?.image;

  // Highlight the primary nav item matching the current route. Mirrors
  // SideMenu's getItemClass so both panels read the same way.
  const primaryNavClass = (targetPath: string) => {
    const isSelected =
      targetPath === "/" ? pathname === "/" : pathname?.startsWith(targetPath);

    return [
      "flex items-center py-1.5 px-2 rounded text-sm transition",
      isSelected ? "bg-info/30" : "hover:bg-info/30",
    ].join(" ");
  };

  return (
    <div className="flex flex-col min-h-screen bg-base-100 text-base-content">
      {/* Top Banner */}
      <TopBanner />
      {/* Header */}
      <header className="app-header text-neutral-content flex justify-between items-center gap-2 px-3 sm:px-5 py-2 sm:py-3 z-50 fixed w-full top-6">
        {/* Organization Switcher */}
        <div className="flex items-center gap-2 min-w-0">
          <button
            type="button"
            onClick={() => setIsMobileNavOpen((prev) => !prev)}
            className="btn btn-ghost btn-sm btn-circle lg:hidden shrink-0"
            aria-label="Toggle navigation"
          >
            <Bars3Icon className="size-6" />
          </button>
          <div data-testid="project-select-header" className="dropdown min-w-0 group">
            <div
              tabIndex={0}
              role="button"
              className="flex items-center gap-3 min-w-0 cursor-pointer py-2"
            >
              {/* Organization Logo (if exists) */}
              {organization?.logoUrl ? (
                <div className="avatar">
                  <div className="w-10 h-10 rounded-lg overflow-hidden bg-base-100 flex items-center justify-center relative">
                    <Image
                      src={organization!.logoUrl}
                      alt={organization?.organizationName ?? "No Organization"}
                      fill
                      sizes="40px"
                      className="object-contain p-1"
                      onError={() => {
                        setOrganization({
                          ...organization,
                          logoUrl: undefined, // Clear the logo URL in the context
                        });
                      }}
                    />
                  </div>
                </div>
              ) : (
                // Fallback to UserGroupIcon if no logo
                <UserGroupIcon className="size-7 sm:size-8 shrink-0" />
              )}

              <div className="flex flex-col min-w-0">
                <span className="text-xs opacity-70">
                  {t.translations.ORGANIZATION}
                </span>
                <h1 className="text-base sm:text-lg font-bold truncate max-w-[45vw] sm:max-w-[18rem]">
                  {organization?.organizationName ?? "No Organization"}
                </h1>
              </div>
              <ChevronDownIcon className="size-7 shrink-0 transition-transform group-focus-within:rotate-180" />
            </div>
            <ul
              tabIndex={0}
              className="dropdown-content menu bg-base-100 text-base-content rounded-box z-[100] w-72 max-w-[90vw] p-2 shadow-xl border border-base-300 mt-2"
            >
              {loadingOrgs ? (
                <li>
                  <div className="flex justify-center p-4">
                    <span className="loading loading-spinner loading-sm"></span>
                  </div>
                </li>
              ) : (
                <>
                  <li className="menu-title">
                    <span className="text-base-content/70">
                      {t.translations.SWITCH_ORGANIZATION}
                    </span>
                  </li>
                  {organizations.map((org) => (
                    <li key={org.id} className="w-full">
                      <a
                        onClick={() => handleOrganizationSwitch(org)}
                        className={`flex items-center gap-2 w-full max-w-full ${
                          organization?.organizationId === org.id
                            ? "active bg-info/60"
                            : ""
                        }`}
                      >
                        <div className="min-w-0 flex-1 overflow-hidden">
                          <div className=" font-medium truncate">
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
                  <div className="divider my-1"></div>
                  <li>
                    <Link href="/select-org" className="hover:bg-base-200">
                      <UserGroupIcon className="size-5" />
                      {t.translations.VIEW_ALL_ORGANIZATIONS}
                    </Link>
                  </li>
                </>
              )}
            </ul>
          </div>
        </div>
        <div className="flex items-center">
          <div>
            <button
              className="btn btn-ghost"
              popoverTarget="ecosystemPopover"
              style={{ anchorName: "--ecosystem-anchor" }}
            >
              {isOpen ? (
                <ChevronUpIcon className="size-6" />
              ) : (
                <ChevronDownIcon className="size-6" />
              )}
            </button>

            <ul
              className="dropdown menu w-55 rounded-box bg-base-100 shadow-sm m-2"
              popover="auto"
              id="ecosystemPopover"
              onToggle={(e) => setIsOpen(e.newState === "open")}
              style={{ positionAnchor: "--ecosystem-anchor" }}
            >
              <li>
                <Image
                  src="/assets/bridgeColor.png"
                  alt="Bridge logo"
                  height={40}
                  width={170}
                  className="rounded cursor-pointer w-full h-auto"
                  onClick={() =>
                    window.open(
                      "https://github.inl.gov/Digital-Engineering/bridge/releases",
                    )
                  }
                />
              </li>
              {/* <li>
                <Image
                  src="/assets/visualize-light.png"
                  alt="Visualize logo"
                  height={40}
                  width={170}
                  className="rounded cursor-pointer w-full h-auto"
                  onClick={() =>
                    window.open(process.env.NEXT_PUBLIC_VISUALIZE_URL, "_blank")
                  }
                />
              </li> */}
            </ul>
          </div>
          {/* Profile */}
          <div className="dropdown dropdown-end shrink-0">
            <div
              tabIndex={0}
              role="button"
              className="cursor-pointer"
              aria-label={formatUserName(displayName) || t.translations.USER}
            >
              <AvatarCell
                image={displayImage ?? undefined}
                name={displayName}
                size={10}
                containerClassName="space-x-0"
              />
            </div>
            <ul
              tabIndex={0}
              className="dropdown-content menu bg-base-100 text-base-content rounded-box w-auto min-w-64 max-w-[90vw] p-2 shadow-xl border border-base-300 mt-2 z-[100]"
            >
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
                    <p className="text-base-content/70 text-sm break-all">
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
                  onClick={handleLogout}
                >
                  <ArrowRightStartOnRectangleIcon className="size-6" />
                  {t.translations.LOGOUT}
                </button>
              </li>
            </ul>
          </div>
          <div className="shrink-0">
            <Image
              src="/assets/nexusWhite.png"
              alt="Logo"
              height={20}
              width={150}
              className="rounded cursor-pointer w-[120px] sm:w-[150px] h-auto"
              onClick={() => router.push("/")}
            />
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
        <div className="fixed top-20 bottom-0 hidden lg:flex z-[55]">
          <aside
            className={
              "h-full border-r border-white/10 w-40 app-header-inverted text-primary-content px-3 py-4 transition-all duration-300 flex flex-col overflow-y-auto"
            }
          >
            <nav className="flex-grow">
              {/* Organization */}
              <h2 className="px-2 text-xs font-semibold uppercase tracking-wide text-primary-content/60">
                {t.translations.ORGANIZATION}
              </h2>
              <ul className="mt-1.5 space-y-1">
                <li>
                  <Link
                    href={"/"}
                    onClick={clearProject}
                    className={primaryNavClass("/")}
                  >
                    <UserGroupIcon className="size-4" />
                    <p className="ml-2">{t.translations.DASHBOARD}</p>
                  </Link>
                </li>
                <OrgAdminRoute>
                  <li>
                    <Link
                      href="/organization_management"
                      className={primaryNavClass("/organization_management")}
                    >
                      <AdjustmentsHorizontalIcon className="size-4" />
                      <p className="ml-2">{t.translations.MANAGEMENT}</p>
                    </Link>
                  </li>
                </OrgAdminRoute>
              </ul>

              <div className="my-3 border-t border-white/10" />

              {/* Data */}
              <h2 className="px-2 text-xs font-semibold uppercase tracking-wide text-primary-content/60">
                {t.translations.DATA}
              </h2>
              <ul className="mt-1.5 space-y-1">
                <li>
                  <Link
                    href="/data_catalog/all_records"
                    className={primaryNavClass("/data_catalog/all_records")}
                  >
                    <MagnifyingGlassIcon className="size-4" />
                    <p className="ml-2">{t.translations.SEARCH}</p>
                  </Link>
                </li>
              </ul>
            </nav>

            {/* Bottom section */}
            <div className="mt-auto">
              <div className="mb-3 border-t border-white/10" />
              <ul className="flex gap-1">
                <li className="id-tooltip group relative flex-1">
                  <Link
                    target="_blank"
                    href={getNexusScalarUrl(
                      process.env.NEXT_PUBLIC_API_URL ?? "",
                    )}
                    prefetch={false}
                    className="flex flex-col items-center gap-1 py-1.5 px-1 rounded text-xs transition hover:bg-info/30"
                  >
                    <CommandLineIcon className="size-4" />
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
                    className="flex flex-col items-center gap-1 py-1.5 px-1 rounded text-xs transition hover:bg-info/30"
                  >
                    <DocumentTextIcon className="size-4" />
                    <p>{t.translations.WIKI}</p>
                  </Link>
                </li>
              </ul>

              {/* Branding */}
              <div className="mt-4 flex flex-col items-center gap-1">
                <Image
                  src="/assets/nexusWhite.png"
                  alt="DeepLynx Nexus"
                  height={20}
                  width={150}
                  className="w-full max-w-[5.5rem] h-auto"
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
