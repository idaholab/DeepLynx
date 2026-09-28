// src/router/layouts.tsx
//
// Infrastructure layouts (new in this migration) — reproduce the Next layout
// boundaries via <Outlet/>. Do not modify the rendered content of the pages
// they wrap. Split out of router.tsx: a module that defines components but
// exports a non-component (the router instance) breaks Vite's Fast Refresh
// boundary detection and forces a full page reload on every edit — this file
// exports only components, router.tsx exports only the router.
import { Outlet, useNavigation } from "react-router-dom";

import LayoutShell from "../app/(home)/components/LayoutShell";
import AuthGuard from "../app/(home)/components/AuthGuard";
import ProjectManagementLoadingSkeleton from "../app/(home)/components/skeletons/ProjectManagementLoadingSkeleton";
import { OrganizationSessionProvider } from "../app/contexts/OrganizationSessionProvider";
import { ProjectSessionProvider } from "../app/contexts/ProjectSessionProvider";
import { RBACProvider } from "../app/(home)/rbac/RBACContext";
import { RBACWrapper } from "../app/(home)/rbac/RBACWrapper";

export function HomeLayout() {
  const navigation = useNavigation();
  // Project Settings' loader makes several sequential API calls; without a
  // fallback here the previously active route stays on screen unchanged for
  // that whole window, reading like a stalled/failed navigation.
  const isLoadingProjectSettings =
    navigation.state === "loading" &&
    navigation.location?.pathname.startsWith("/project_management");

  return (
    <AuthGuard>
      <OrganizationSessionProvider>
        <ProjectSessionProvider>
          <RBACWrapper>
            <LayoutShell>
              {isLoadingProjectSettings ? (
                <ProjectManagementLoadingSkeleton />
              ) : (
                <Outlet />
              )}
            </LayoutShell>
          </RBACWrapper>
        </ProjectSessionProvider>
      </OrganizationSessionProvider>
    </AuthGuard>
  );
}

export function OrgSelectionLayout() {
  return (
    <RBACProvider>
      <OrganizationSessionProvider>
        <div className="min-h-screen bg-base-200">
          <Outlet />
        </div>
      </OrganizationSessionProvider>
    </RBACProvider>
  );
}
