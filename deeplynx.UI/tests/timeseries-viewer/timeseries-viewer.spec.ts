import { test, expect } from "../fixtures";
import { sysAdmin, ORGS, PROJECTS } from "../deeplynx-config";
import path from "path";
import os from "os";
import fs from "fs";
import { clickToBrowse, deleteRecordIfExists, getOrgIdByName } from "../helpers/upload-helpers"; // TODO: confirm actual import path for these helpers

test.describe("Plot Tab", () => {
    test.use({
        actingUser: sysAdmin,
        actingOrg: ORGS.orgA,
        actingProject: PROJECTS.projectX,
    });

    let orgId: string;
    let uniqueName: string;
    let filePath: string;
    let createdRecord: { recordId: string; projectId: string } | null = null;

    const csvContent = 'Date, Candy Eaten\n20050101, 5\n20050102, 6\n20050103, 3\n20050104, 15\n20050105, 3\n20050106, 5\n20050107, 9\n20050108, 12\n20050109, 6\n20050110, 9\n20050111, 6\n20050112, 3\n20050113, 2';

    test.beforeAll(async ({ request }) => {
        orgId = await getOrgIdByName(request, ORGS.orgA.name);
    });

    test.beforeEach(async ({}, testInfo) => {
        uniqueName = `${testInfo.testId}-timeseries-test-file.csv`;
        filePath = path.join(os.tmpdir(), uniqueName);
        await fs.promises.writeFile(filePath, csvContent, 'utf8');
        createdRecord = null;
    });

    test.afterEach(async ({ request }) => {
        if (fs.existsSync(filePath)) {
            fs.unlinkSync(filePath);
        }
        await deleteRecordIfExists({ request }, createdRecord, orgId);
    });

    // Shared helper: upload the file, navigate to the record, open the Plot tab.
    // Called at the top of each test body so `createdRecord` and the page
    // navigation stay in the same scope (avoids cross-hook null-narrowing issues).
    async function uploadAndOpenPlotTab(page: import("@playwright/test").Page) {
        createdRecord = await clickToBrowse({ page }, uniqueName, filePath);
        if (!createdRecord) {
            throw new Error("clickToBrowse did not return a created record");
        }
        const record = createdRecord;

        await page.goto(`/record?recordId=${record.recordId}&projectId=${record.projectId}`);
        await page.getByText("Plot", { exact: true }).click();
        await expect(page.getByRole("heading", { name: "Plot" })).toBeVisible({ timeout: 15000 });
    }

    test("Plot tab renders with heading", async ({ page }) => {
        test.setTimeout(120_000);
        await uploadAndOpenPlotTab(page);
        await expect(page.getByRole("heading", { name: "Plot" })).toBeVisible();
    });

    test("Chart renders", async ({ page }) => {
        test.setTimeout(120_000);
        await uploadAndOpenPlotTab(page);
        await expect(page.locator('canvas')).toBeVisible();
    });

    test("Set Up tab is visible", async ({ page }) => {
        test.setTimeout(120_000);
        await uploadAndOpenPlotTab(page);
        await expect(page.getByText("Set Up", { exact: true })).toBeVisible();
    });

    test("Data Check tab is visible", async ({ page }) => {
        test.setTimeout(120_000);
        await uploadAndOpenPlotTab(page);
        await expect(page.getByText("Data Check")).toBeVisible();
    });

    test("Data Schema tab is visible", async ({ page }) => {
        test.setTimeout(120_000);
        await uploadAndOpenPlotTab(page);
        const bottomSection = page
            .locator("section")
            .filter({ hasText: "Set UpData CheckData" });
        await expect(bottomSection.getByText("Data Schema")).toBeVisible();
    });

    test("Plot Options section is visible in sidebar", async ({ page }) => {
        test.setTimeout(120_000);
        await uploadAndOpenPlotTab(page);
        await expect(page.getByText("Plot Options")).toBeVisible();
    });
});