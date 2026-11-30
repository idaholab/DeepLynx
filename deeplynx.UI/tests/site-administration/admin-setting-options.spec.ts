import { test, expect, type Page } from "../fixtures";
import { sysAdmin, orgAdminA, projectAdminX, standardUserX, ORGS, PROJECTS } from "../deeplynx-config";

// Each describe block below acts as a different account to verify that
// settings visibility scales down correctly with role: sysAdmin sees
// everything, down to standardUserX who sees no settings at all.
//
// sysAdmin and orgAdminA have no provisioned project of their own, so
// actingProject is used to put them on a project dashboard — otherwise
// the project management link would never be reachable for either of them.

async function openUserMenu(page: Page) {
  await page.getByRole("button", { name: "User menu" }).click();
}

const siteManagementLink = (page: Page) =>
  page.locator('a[href="/site_management"]');
const organizationManagementLink = (page: Page) =>
  page.getByTestId("nav-organization-management");
const projectManagementLink = (page: Page) =>
  page.getByTestId("nav-project-management");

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
    await expect(projectManagementLink(page)).toBeVisible();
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
    await expect(projectManagementLink(page)).toBeVisible();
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
    await expect(projectManagementLink(page)).toBeVisible();
  });
});

// Standard User Acting
test.describe("Standard user settings visibility", () => {
  test.use({ actingUser: standardUserX });

  test("sees no settings links at all", async ({ page }) => {
    await openUserMenu(page);
    await expect(siteManagementLink(page)).not.toBeVisible();
    await expect(organizationManagementLink(page)).not.toBeVisible();
    await expect(projectManagementLink(page)).not.toBeVisible();
  });
});