import { test, expect, type Page } from "../fixtures";
import { sysAdmin, ORGS } from "../deeplynx-config";

test.describe("Select Organization", () => {
  test.use({
    actingUser: sysAdmin,
    actingOrg: ORGS.orgA,
  });

  const getOrgTrigger = (page: Page) =>
    page.getByTestId("project-select-header").getByRole("button");

  test("dropdown shows the Switch Organization header", async ({ page }) => {
    await getOrgTrigger(page).click();

    await expect(page.getByText("Switch Organization")).toBeVisible();
  });

  test("clicking the Organization dropdown shows the current organization", async ({
    page,
  }) => {
    await getOrgTrigger(page).click();

    const currentOrgRow = page.locator(
      '[data-testid="org-switcher-option"][data-current="true"]',
    );
    await expect(currentOrgRow).toBeVisible();
    await expect(currentOrgRow).toContainText(ORGS.orgA.name);
  });

  test("Organization dropdown has a button to view all organizations", async ({
    page,
  }) => {
    await getOrgTrigger(page).click();

    await expect(page.getByTestId("org-switcher-view-all")).toBeVisible();
  });

  test("Clicking the View All Organizations button opens Select Org", async ({
    page,
  }) => {
    await getOrgTrigger(page).click();

    await page.getByTestId("org-switcher-view-all").click();
    await expect(page).toHaveURL("/select-org");
  });
});