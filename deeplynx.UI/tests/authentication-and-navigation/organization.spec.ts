import { sysAdmin, ORGS } from "../deeplynx-config";
import { test, expect, type Page } from "../fixtures";

test.describe("Organizations", () => {
  test.use({
    actingUser: sysAdmin,
    actingOrg: ORGS.orgA,
  });

  const getOrgTrigger = (page: Page) =>
    page.getByTestId("project-select-header").getByRole("button");

  test("user is automatically assigned an organization on startup", async ({
    page,
  }) => {
    const orgTrigger = getOrgTrigger(page);
    await expect(orgTrigger).toBeVisible();
    await expect(orgTrigger).not.toHaveText("No Organization");
  });

  test("clicking the Organization dropdown shows the current organization", async ({
    page,
  }) => {
    await getOrgTrigger(page).click();

    const rows = page.locator('[data-testid="org-switcher-option"]');
    console.log(await rows.evaluateAll(els =>
      els.map(el => ({
        orgId: el.getAttribute('data-org-id'),
        current: el.getAttribute('data-current'),
      }))
    ));

    console.log(await page.evaluate(() =>
      localStorage.getItem('organizationSession')
    ));

    // The current org's row is marked with data-current="true", independent of
    // the badge's conditional render and locale-independent.
    const currentOrgRow = page.locator(
      '[data-testid="org-switcher-option"][data-current="true"]',
    );
    await expect(currentOrgRow).toBeVisible();
    await expect(currentOrgRow).toContainText(ORGS.orgA.name);
    await expect(
      currentOrgRow.getByTestId("org-switcher-current-badge"),
    ).toBeVisible();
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

    const viewAll = page.getByTestId("org-switcher-view-all");
    await expect(viewAll).toBeVisible();
    await viewAll.click();

    await expect(page).toHaveURL("/select-org");
  });
});