import { test, expect } from "../fixtures";
import { sysAdmin, ORGS, PROJECTS } from "../deeplynx-config";
import * as fs from 'fs';
import * as path from 'path';
import * as os from 'os';
import {
  getOrgIdByName,
  navigateToUploadCenter,
  clickToBrowse,
  deleteRecordIfExists,
} from "../helpers/upload-helpers";

test.describe("Timeseries Viewer", () => {
  test.use({
    actingUser: sysAdmin,
    actingOrg: ORGS.orgA,
    actingProject: PROJECTS.projectX,
  });

  let orgId: string;
  let filePath: string;
  let createdRecord: { recordId: string; projectId: string } | null = null;
  const fileName = `${Date.now()}-${Math.random().toString(36).slice(2)}-timeseries-viewer-test-file.csv`;

  test.beforeAll(async ({ page, request }) => {
    orgId = await getOrgIdByName(request, ORGS.orgA.name);

    // Create a timeseries file locally once, and upload it once, so every
    // test in this file can reuse the same record's Plot tab instead of
    // re-uploading per test.
    filePath = path.join(os.tmpdir(), fileName);
    const csvContent = 'Date, Candy Eaten\n20050101, 5\n20050102, 6\n20050103, 3\n20050104, 15\n20050105, 3\n20050106, 5\n20050107, 9\n20050108, 12\n20050109, 6\n20050110, 9\n20050111, 6\n20050112, 3\n20050113, 2';
    await fs.promises.writeFile(filePath, csvContent, 'utf8');

    await navigateToUploadCenter(page);
    createdRecord = await clickToBrowse({ page }, fileName, filePath);
  });

  test.afterAll(async ({ request }) => {
    if (fs.existsSync(filePath)) {
      fs.unlinkSync(filePath);
    }
    await deleteRecordIfExists({ request }, createdRecord, orgId);
  });

  test.beforeEach(async ({ page }) => {
    if (!createdRecord) {
      throw new Error("Timeseries test record was not created in beforeAll");
    }

    // Navigate directly to the record's page, then open its Plot tab
    // (Timeseries Viewer is no longer a standalone sidebar page/route).
    await page.goto(`/record?recordId=${createdRecord.recordId}&projectId=${createdRecord.projectId}`);
    await page.waitForURL(/\/record\?/);

    await page.getByText('Plot', { exact: true }).click();

    // Wait for the heading to confirm client-side render is done.
    // Needs a longer timeout because the page has async loading gates.
    await expect(
      page.getByRole("heading", { name: "Timeseries", exact: true }),
    ).toBeVisible({ timeout: 15000 });
  });

  test("Timeseries Viewer page renders with heading", async ({ page }) => {
    await expect(
      page.getByRole("heading", { name: "Timeseries", exact: true }),
    ).toBeVisible();
  });

  test("Set Up tab is visible", async ({ page }) => {
    await expect(
      page.getByText("Set Up", { exact: true }),
    ).toBeVisible();
  });

  test("Data Check tab is visible", async ({ page }) => {
    await expect(page.getByText("Data Check")).toBeVisible();
  });

  test("Data Schema tab is visible", async ({ page }) => {
    const bottomSection = page.locator('section').filter({ hasText: 'Set UpData CheckData' });
    await expect(bottomSection.getByText("Data Schema")).toBeVisible();
  });

  test("Plot Options section is visible in sidebar", async ({ page }) => {
    await expect(page.getByText("Plot Options")).toBeVisible();
  });
});