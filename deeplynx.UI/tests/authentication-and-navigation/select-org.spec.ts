import { test, expect } from "../fixtures";
import { sysAdmin, ORGS, PROJECTS } from "../deeplynx-config";

test.describe("Select Organization", () => {
  test.use({
    actingUser: sysAdmin,
    actingOrg: ORGS.orgA,
  });

  test("Organization dropdown trigger is visible in the header", async ({
    page,
  }) => {
    const orgDropdown = page
      .getByTestId("project-select-header")
      .locator('[role="button"]');
    await expect(orgDropdown).toBeVisible();
  });

  test("clicking the Organization dropdown shows the Switch Organization label", async ({
    page,
  }) => {
    const dropdownTrigger = page
      .getByTestId("project-select-header")
      .locator('[role="button"]');
    await dropdownTrigger.click();

    await expect(page.getByText("Switch Organization")).toBeVisible();
  });

  test("Organization dropdown has a button to view all organizations", async ({
    page,
  }) => {
    const dropdownTrigger = page
      .getByTestId("project-select-header")
      .locator('[role="button"]');
    await dropdownTrigger.click();

    const dropdownContent = page.getByRole("link", {
      name: "View All Organizations",
    });
    await expect(dropdownContent).toBeVisible();
  });

  test("Clicking the View All Organizations button opens Select Org", async ({
    page,
  }) => {
    const dropdownTrigger = page
      .getByTestId("project-select-header")
      .locator('[role="button"]');
    await dropdownTrigger.click();
    await page.getByRole("link", { name: "View All Organizations" }).click();
    await page.waitForLoadState("networkidle");
    await expect(page).toHaveURL("/select-org");
  });
});