import { test, expect, Page } from "../fixtures";
import { sysAdmin, orgAdminA, projectAdminX, standardUserX, ORGS, PROJECTS } from "../deeplynx-config";

// Each describe block below acts as a different account to verify that
// settings visibility scales down correctly with role: sysAdmin sees
// everything, down to standardUserX who sees no settings at all.
//
// NOTE: "Site Management" (sysAdmin-only) and "Management" (org-admin) are
// no longer standalone top-level links with the names this suite originally
// assumed ("Admin Settings" / "Organization Settings"):
//   - Site Management lives inside the header avatar dropdown menu
//     (opened via the "User menu" button) — it is not visible until that
//     dropdown is open.
//   - Management is a sidebar item under the "Organization" section,
//     visible directly, no dropdown needed.
// Both are targeted by href here rather than by visible text, since their
// rendered text comes from translation keys (SITE_MANAGEMENT / MANAGEMENT)
// that aren't confirmed to literally read "Admin Settings" / "Organization
// Settings". If you'd like these targeted by accessible name instead, add
// an aria-label to each Link (matching the aria-label="Project Settings"
// pattern already used in SideMenu.tsx) and swap the locators below for
// page.getByRole("link", { name: ... }).
//
// sysAdmin and orgAdminA have no provisioned project of their own, so
// actingProject is used to put them on a project dashboard — otherwise
// "Project Settings" would never be reachable to check for either of them.

async function openUserMenu(page: Page) {
  await page.getByRole("button", { name: "User menu" }).click();
}

const siteManagementLink = (page: Page) => page.locator('a[href="/site_management"]');
const organizationManagementLink = (page: Page) => page.locator('a[href="/organization_management"]');

// SysAdmin Acting
test.describe("SysAdmin settings visibility", () => {
  test.use({ actingUser: sysAdmin, actingOrg: ORGS.orgA, actingProject: PROJECTS.projectX });

  test("sees the sysAdmin settings link", async ({ page }) => {
    await openUserMenu(page);
    await expect(siteManagementLink(page)).toBeVisible();
  });

  test("sees the organization settings link", async ({ page }) => {
    await expect(organizationManagementLink(page)).toBeVisible();
  });

  test("sees the project settings link", async ({ page }) => {
    await expect(page.getByRole("link", { name: "Project Settings" })).toBeVisible();
  });
});

// OrgAdmin Acting
test.describe("Org admin settings visibility", () => {
  test.use({ actingUser: orgAdminA, actingProject: PROJECTS.projectX });

  test("does not see the sysAdmin settings link", async ({ page }) => {
    await openUserMenu(page);
    await expect(siteManagementLink(page)).not.toBeVisible();
  });

  test("sees the organization settings link", async ({ page }) => {
    await expect(organizationManagementLink(page)).toBeVisible();
  });

  test("sees the project settings link", async ({ page }) => {
    await expect(page.getByRole("link", { name: "Project Settings" })).toBeVisible();
  });
});

// Project Admin Acting
test.describe("Project admin settings visibility", () => {
  test.use({ actingUser: projectAdminX });

  test("does not see the sysAdmin settings link", async ({ page }) => {
    await openUserMenu(page);
    await expect(siteManagementLink(page)).not.toBeVisible();
  });

  test("does not see the organization settings link", async ({ page }) => {
    await expect(organizationManagementLink(page)).not.toBeVisible();
  });

  test("sees the project settings link", async ({ page }) => {
    await expect(page.getByRole("link", { name: "Project Settings" })).toBeVisible();
  });
});

// Standard User Acting
test.describe("Standard user settings visibility", () => {
  test.use({ actingUser: standardUserX });

  test("sees no settings links at all", async ({ page }) => {
    await openUserMenu(page);
    await expect(siteManagementLink(page)).not.toBeVisible();
    await expect(organizationManagementLink(page)).not.toBeVisible();
    await expect(page.getByRole("link", { name: "Project Settings" })).not.toBeVisible();
  });
});