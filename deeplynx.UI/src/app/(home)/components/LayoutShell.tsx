// src/app/(home)/components/LayoutShell.tsx
"use client";

import { useLanguage } from "@/app/contexts/Language";
import { useOrganizationSession } from "@/app/contexts/OrganizationSessionProvider";
import { useProjectSession } from "@/app/contexts/ProjectSessionProvider";
import { useSafeSession } from "@/app/hooks/useSafeSession";
import { getAllOrganizationsForUser } from "@/app/lib/client_service/organization_services.client";
import { getNexusScalarUrl } from "@/app/lib/api-version";
import { isRunHidden } from "@/app/lib/feature_flags";
import {
  AdjustmentsHorizontalIcon,
  ArrowRightStartOnRectangleIcon,
  Bars3Icon,
  BookOpenIcon,
  ChevronDownIcon,
  ChevronUpIcon,
  Cog6ToothIcon,
  CommandLineIcon,
  GlobeAmericasIcon,
  PlayIcon,
  QuestionMarkCircleIcon,
  UserCircleIcon,
  UserGroupIcon,
} from "@heroicons/react/24/outline";
import { signOutTo } from "@/app/lib/auth/authClient";
import Image from "next/image";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useCallback, useEffect, useState, type ReactNode } from "react";
import { OrgAdminRoute, SysAdminRoute } from "../rbac/RBACComponents";
import { useRBAC } from "../rbac/useRBAC";
import { OrganizationResponseDto } from "../types/responseDTOs";
import { Banner } from "./Banner";
import OrganizationSwitcher from "./OrganizationSwitcher";
import SideMenu from "./SideMenu";
import TopBanner from "./VulnerabilityBanner";
import UserMenu from "./UserMenu";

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
  const [isUserDropdownOpen, setIsUserDropdownOpen] = useState(false);
  const [isMobileNavOpen, setIsMobileNavOpen] = useState(false);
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

  useEffect(() => {
    setIsMobileNavOpen(false);
    setIsUserDropdownOpen(false);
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

  const handleLogoError = useCallback(() => {
    if (!organization) return;
    setOrganization({
      ...organization,
      logoUrl: undefined, // Clear the logo URL in the context
    });
  }, [organization, setOrganization]);

  const handleUserMenuToggle = useCallback(
    () => setIsUserDropdownOpen((open) => !open),
    [],
  );

  const handleUserMenuClose = useCallback(
    () => setIsUserDropdownOpen(false),
    [],
  );

  const displayImage = session?.user?.image;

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
          <OrganizationSwitcher
            t={t}
            organization={organization}
            organizations={organizations}
            loadingOrgs={loadingOrgs}
            onLogoError={handleLogoError}
            onSwitch={handleOrganizationSwitch}
          />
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
                <UserMenu
                  t={t}
                  displayName={displayName}
                  displayEmail={displayEmail}
                  displayImage={displayImage}
                  isOpen={isUserDropdownOpen}
                  onToggle={handleUserMenuToggle}
                  onClose={handleUserMenuClose}
                  onLogout={handleLogout}
                />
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
