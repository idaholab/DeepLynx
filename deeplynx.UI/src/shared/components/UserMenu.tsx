// src/app/(home)/components/UserMenu.tsx
"use client";

import { memo } from "react";
import Link from "next/link";
import {
  ArrowRightStartOnRectangleIcon,
  Cog6ToothIcon,
  UserCircleIcon,
} from "@heroicons/react/24/outline";
import type { useLanguage } from "@/core/providers/Language";
import AvatarCell from "./Avatar";

const formatUserName = (fullName?: string | null): string => {
  if (!fullName) return "";

  const parts = fullName.trim().split(/\s+/);
  const firstName = parts[0] ?? "";
  const lastName = parts[parts.length - 1] ?? "";
  return [firstName, lastName].filter(Boolean).join(" ");
};

interface UserMenuProps {
  t: ReturnType<typeof useLanguage>["t"];
  displayName?: string | null;
  displayEmail?: string | null;
  displayImage?: string | null;
  isOpen: boolean;
  onToggle: () => void;
  onClose: () => void;
  onLogout: () => void;
}

const UserMenu = memo(function UserMenu({
  t,
  displayName,
  displayEmail,
  displayImage,
  isOpen,
  onToggle,
  onClose,
  onLogout,
}: UserMenuProps) {
  return (
    <div className="relative flex justify-center">
      <button type="button" className="cursor-pointer" onClick={onToggle}>
        <UserCircleIcon className="size-10" />
      </button>
      {isOpen && (
        <>
          <div className="fixed inset-0 z-[100]" onClick={onClose} />
          <ul className="menu bg-base-100 text-base-content rounded-box w-auto min-w-52 max-w-[90vw] p-2 shadow-xl border border-base-300 fixed right-4 lg:right-auto lg:left-20 bottom-4 z-[101]">
            <li>
              <div className="flex bg-base-100">
                <AvatarCell
                  image={displayImage ?? undefined}
                  name={displayName ?? ""}
                  size={20}
                />
                <div className="flex-1 min-w-0">
                  <h1 className="font-bold text-lg text-base-content">
                    {formatUserName(displayName)}
                  </h1>
                  <p className="text-base-content/70 text-sm">{displayEmail}</p>
                </div>
              </div>
            </li>
            <li className="mt-2">
              <Link href="/settings" className="text-base-content hover:bg-base-200">
                <Cog6ToothIcon className="size-6" />
                {t.translations.SETTINGS}
              </Link>
            </li>
            <li>
              <button
                className="text-base-content hover:bg-base-200"
                onClick={() => {
                  onClose();
                  onLogout();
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
  );
});

export default UserMenu;
