// src/router/layouts.tsx
//
// Infrastructure layouts (new in this migration) — reproduce the Next layout
// boundaries via <Outlet/>. Do not modify the rendered content of the pages
// they wrap. Split out of router.tsx: a module that defines components but
// exports a non-component (the router instance) breaks Vite's Fast Refresh
// boundary detection and forces a full page reload on every edit — this file
// exports only components, router.tsx exports only the router.
import { Outlet } from "react-router-dom";

import LayoutShell from "../app/(home)/components/LayoutShell";
import AuthGuard from "../app/(home)/components/AuthGuard";
import { OrganizationSessionProvider } from "../app/contexts/OrganizationSessionProvider";
import { ProjectSessionProvider } from "../app/contexts/ProjectSessionProvider";
import { RBACProvider } from "../app/(home)/rbac/RBACContext";
import { RBACWrapper } from "../app/(home)/rbac/RBACWrapper";

export function HomeLayout() {
  return (
    <AuthGuard>
      <OrganizationSessionProvider>
        <ProjectSessionProvider>
          <RBACWrapper>
            <LayoutShell>
              <Outlet />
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
