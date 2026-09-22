// src/app/(home)/components/OrganizationSwitcher.tsx
"use client";

import { memo } from "react";
import Image from "next/image";
import Link from "next/link";
import { ChevronDownIcon, UserGroupIcon } from "@heroicons/react/24/outline";
import type { useLanguage } from "@/app/contexts/Language";
import type { OrganizationSession } from "@/app/contexts/OrganizationSessionProvider";
import { OrganizationResponseDto } from "../types/responseDTOs";

interface OrganizationSwitcherProps {
  t: ReturnType<typeof useLanguage>["t"];
  organization: OrganizationSession | null;
  organizations: OrganizationResponseDto[];
  loadingOrgs: boolean;
  onLogoError: () => void;
  onSwitch: (org: OrganizationResponseDto) => void;
}

const OrganizationSwitcher = memo(function OrganizationSwitcher({
  t,
  organization,
  organizations,
  loadingOrgs,
  onLogoError,
  onSwitch,
}: OrganizationSwitcherProps) {
  return (
    <div className="dropdown min-w-0 group">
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
                src={organization.logoUrl}
                alt={organization?.organizationName ?? "No Organization"}
                fill
                sizes="40px"
                className="object-contain p-1"
                onError={onLogoError}
              />
            </div>
          </div>
        ) : (
          // Fallback to UserGroupIcon if no logo
          <UserGroupIcon className="size-7 sm:size-8 shrink-0" />
        )}

        <div className="flex flex-col min-w-0">
          <span className="text-xs opacity-70">{t.translations.ORGANIZATION}</span>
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
                  onClick={() => onSwitch(org)}
                  className={`flex items-center gap-2 w-full max-w-full ${
                    organization?.organizationId === org.id
                      ? "active bg-info/60"
                      : ""
                  }`}
                >
                  <div className="min-w-0 flex-1 overflow-hidden">
                    <div className=" font-medium truncate">{org.name}</div>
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
  );
});

export default OrganizationSwitcher;
