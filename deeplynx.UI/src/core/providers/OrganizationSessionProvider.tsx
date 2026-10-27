// src/core/providers/OrganizationSessionProvider.tsx
"use client";

import React, {
  createContext,
  useContext,
  useEffect,
  useState,
  useCallback,
  useMemo,
} from "react";
import type { ReactNode, Context } from "react";
import { useParams } from "next/navigation";
import {
  fetchOrganizationLogo,
  getOrganization,
} from "@/shared/api/organizationServices";
import { applyOrganizationTheme } from "@/shared/themes/themeMode";

export interface OrganizationSession {
  organizationId: string | number;
  organizationName: string;
  logoUrl?: string;
  banner?: string | null;
  themeName?: string | null;
  disableFileTransfer?: boolean;
}

interface OrganizationSessionContextType {
  organization: OrganizationSession | null;
  setOrganization: (organization: OrganizationSession) => void;
  clearOrganization: () => void;
  hasLoaded: boolean;
}

const OrganizationSessionContext: Context<
  OrganizationSessionContextType | undefined
> = createContext<OrganizationSessionContextType | undefined>(undefined);

export const useOrganizationSession = (): OrganizationSessionContextType => {
  const context = useContext(OrganizationSessionContext);
  if (!context) {
    throw new Error(
      "useOrganizationSession must be used within an OrganizationSessionProvider",
    );
  }
  return context;
};

export const OrganizationSessionProvider = ({
  children,
}: {
  children: ReactNode;
}): React.JSX.Element => {
  const { orgId: urlOrgId } = useParams<{ orgId?: string }>();
  const [organization, setOrganizationState] =
    useState<OrganizationSession | null>(null);
  const [hasLoaded, setHasLoaded] = useState(false);

  // On mount, restore from localStorage OR cookies
  useEffect(() => {
    const storedLocal = localStorage.getItem("organizationSession");
    const storedCookie = document.cookie
      .split("; ")
      .find((row) => row.startsWith("organizationSession="))
      ?.split("=")[1];

    const stored =
      storedLocal || (storedCookie ? decodeURIComponent(storedCookie) : null);

    if (stored) {
      try {
        const parsed: OrganizationSession = JSON.parse(stored);
        setOrganizationState(parsed);
      } catch {
        console.warn("Failed to parse stored organization session.");
      }
    }
    setHasLoaded(true);
  }, []);

  useEffect(() => {
    if (!hasLoaded) return;

    applyOrganizationTheme(organization?.themeName ?? "default");
  }, [hasLoaded, organization?.themeName]);

  // URL is the source of truth once /organizations/:orgId is in the address
  // bar: seed a minimal session from it when it disagrees with what's
  // stored (deep link, org switch via back/forward, or first load). The
  // fetch-full-organization effect below picks up the resulting
  // organizationId change and fills in the rest.
  useEffect(() => {
    if (!hasLoaded || !urlOrgId) return;
    if (organization && String(organization.organizationId) === String(urlOrgId)) {
      return;
    }
    setOrganizationState({ organizationId: urlOrgId, organizationName: "" });
  }, [hasLoaded, urlOrgId, organization]);

  // Fetch full organization data (and its logo) when organizationId changes.
  // Both come from separate endpoints, but merging them into a single state
  // update instead of two avoids a second app-wide context re-render on
  // every navigation into the home layout.
  useEffect(() => {
    const organizationId = organization?.organizationId;
    if (!organizationId) return;

    const fetchFullOrganization = async () => {
      try {
        const [fullOrg, logo] = await Promise.all([
          getOrganization(Number(organizationId)),
          fetchOrganizationLogo(Number(organizationId)).catch((error) => {
            console.error("Failed to load organization logo:", error);
            return null;
          }),
        ]);

        setOrganizationState((prev) => {
          if (!prev) return prev;

          const updated = {
            ...prev,
            organizationName: prev.organizationName || fullOrg.name,
            banner: fullOrg.banner ?? null,
            themeName: fullOrg.theme ?? "default",
            disableFileTransfer: fullOrg.disableFileTransfer ?? false,
            logoUrl: logo?.blobUrl ?? prev.logoUrl,
          };
          const serialized = JSON.stringify(updated);
          localStorage.setItem("organizationSession", serialized);

          const maxAge = 30 * 24 * 60 * 60;
          document.cookie = `organizationSession=${encodeURIComponent(
            serialized,
          )}; path=/; max-age=${maxAge}; SameSite=Lax`;

          return updated;
        });
      } catch (error) {
        console.error("Failed to fetch full organization data:", error);
      }
    };

    fetchFullOrganization();
  }, [organization?.organizationId]);

  // Save to BOTH localStorage and cookies
  const setOrganization = useCallback((org: OrganizationSession) => {
    setOrganizationState(org);
    const serialized = JSON.stringify(org);

    // Save to localStorage
    localStorage.setItem("organizationSession", serialized);

    // Save to cookie (expires in 30 days, accessible by server)
    const maxAge = 30 * 24 * 60 * 60; // 30 days in seconds
    document.cookie = `organizationSession=${encodeURIComponent(
      serialized,
    )}; path=/; max-age=${maxAge}; SameSite=Lax`;
  }, []);

  const clearOrganization = useCallback(() => {
    setOrganizationState(null);
    localStorage.removeItem("organizationSession");
    document.cookie = "organizationSession=; path=/; max-age=0";
  }, []);

  const value = useMemo(
    () => ({ organization, setOrganization, clearOrganization, hasLoaded }),
    [organization, setOrganization, clearOrganization, hasLoaded],
  );

  return (
    <OrganizationSessionContext.Provider value={value}>
      {children}
    </OrganizationSessionContext.Provider>
  );
};