// src/shared/components/OrganizationSwitcher.tsx
"use client";

import { memo } from "react";
import Image from "next/image";
import Link from "next/link";
import { ChevronDownIcon, UserGroupIcon } from "@heroicons/react/24/outline";
import type { useLanguage } from "@/core/providers/Language";
import type { OrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { OrganizationResponseDto } from "@/shared/types/responseDTOs";

interface OrganizationSwitcherProps {
  t: ReturnType<typeof useLanguage>["t"];
  organization: OrganizationSession | null;
  organizations: OrganizationResponseDto[];
  loadingOrgs: boolean;
  onLogoError: () => void;
  onSwitch: (org: OrganizationResponseDto) => void;
}

const getOrgInitials = (name?: string | null): string => {
  if (!name) return "";
  const parts = name.trim().split(/\s+/);
  const first = parts[0]?.[0] ?? "";
  const second = parts.length > 1 ? (parts[parts.length - 1]?.[0] ?? "") : "";
  return (first + second).toUpperCase();
};

const OrganizationSwitcher = memo(function OrganizationSwitcher({
  t,
  organization,
  organizations,
  loadingOrgs,
  onLogoError,
  onSwitch,
}: OrganizationSwitcherProps) {
  const switcherLabel = organization?.organizationName ?? "No Organization";

  return (
    <div
      data-testid="project-select-header"
      className="dropdown min-w-0 group relative z-0 focus-within:z-[110]"
    >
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
                onError={onLogoError}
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
                        alt={organization?.organizationName ?? "No Organization"}
                        fill
                        sizes="24px"
                        className="object-contain p-0.5"
                        onError={onLogoError}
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
              {organizations.map((org) => {
              const isCurrent =
                organization?.organizationId != null &&
                String(organization.organizationId) === String(org.id);

              return (
                <li key={org.id} className="w-full block">
                  <a
                    data-testid="org-switcher-option"
                    data-org-id={org.id}
                    data-current={isCurrent}
                    onClick={() => onSwitch(org)}
                    className={`flex items-center gap-2 !w-full max-w-full ${
                      isCurrent ? "active bg-info/60" : ""
                    }`}
                  >
                    <div className="min-w-0 flex-1 overflow-hidden">
                      <div className="font-medium truncate">{org.name}</div>
                      {org.description && (
                        <div className="text-xs opacity-70 truncate">{org.description}</div>
                      )}
                    </div>
                    {isCurrent && (
                      <span
                        data-testid="org-switcher-current-badge"
                        className="badge badge-sm shrink-0 whitespace-nowrap !text-base-content"
                      >
                        {t.translations.CURRENT}
                      </span>
                    )}
                  </a>
                </li>
              );
            })}
            </ul>
            <div className="shrink-0 border-t border-base-300 bg-base-100 p-2">
              <Link
                href="/select-org"
                data-testid="org-switcher-view-all"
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
  );
});

export default OrganizationSwitcher;