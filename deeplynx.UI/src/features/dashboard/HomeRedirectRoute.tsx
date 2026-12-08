// Loader-only route for "/" (see routeTable.tsx's `dashboard` node). The
// dashboard it used to render now lives at `organizations/:orgId`, which is
// org-scoped by URL rather than by cookie — so "/" survives purely as the
// entry point that resolves the active org from the cookie and forwards. It
// stays reachable because several call sites push "/" when they have no
// orgId to hand: post-login (SigninPage), post-logout and org switch
// (LayoutShell), and the NotFound / Unauthorized "go home" links.
import { redirect, type LoaderFunction } from "react-router-dom";

import { paths } from "@/core/router/paths";
import { readOrganizationId } from "@/core/router/session";

export const homeRedirectLoader: LoaderFunction = () => {
  const organizationId = readOrganizationId();
  if (organizationId == null) {
    throw redirect("/select-org");
  }
  throw redirect(paths.organizationDashboard({ orgId: organizationId }));
};
