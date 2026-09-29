// src/core/router/layouts.tsx
//
// Infrastructure layouts (new in this migration) — reproduce the Next layout
// boundaries via <Outlet/>. Do not modify the rendered content of the pages
// they wrap. Split out of router.tsx: a module that defines components but
// exports a non-component (the router instance) breaks Vite's Fast Refresh
// boundary detection and forces a full page reload on every edit — this file
// exports only components, router.tsx exports only the router.
import { Outlet, useNavigation } from "react-router-dom";

import LayoutShell from "@/shared/components/LayoutShell";
import AuthGuard from "@/shared/components/AuthGuard";
import ProjectManagementLoadingSkeleton from "@/shared/components/skeletons/ProjectManagementLoadingSkeleton";
import { OrganizationSessionProvider } from "@/core/providers/OrganizationSessionProvider";
import { ProjectSessionProvider } from "@/core/providers/ProjectSessionProvider";
import { RBACProvider } from "@/shared/rbac/RBACContext";
import { RBACWrapper } from "@/shared/rbac/RBACWrapper";

export function HomeLayout() {
  const navigation = useNavigation();
  // Project Settings' loader makes several sequential API calls; without a
  // fallback here the previously active route stays on screen unchanged for
  // that whole window, reading like a stalled/failed navigation.
  const isLoadingProjectSettings =
    navigation.state === "loading" &&
    navigation.location?.pathname.includes("/project_management");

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

// Path-owning parent routes for the `/organizations/:orgId[/projects/:projectId]`
// hierarchy (see routes.tsx). Pure <Outlet/> passthroughs — org/project
// context sync happens inside OrganizationSessionProvider/ProjectSessionProvider
// (both already mounted once, above these, in HomeLayout) by reading
// useParams(); these components exist only so the route tree has somewhere
// to hang the :orgId/:projectId segments and their loaders.
export function OrganizationLayout() {
  return <Outlet />;
}

export function ProjectLayout() {
  return <Outlet />;
}
