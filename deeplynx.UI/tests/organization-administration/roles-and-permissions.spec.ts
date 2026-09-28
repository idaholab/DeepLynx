import { test, expect, Page, APIRequestContext } from "../fixtures";
import { ORGS, PROJECTS, orgAdminA } from "../deeplynx-config";
import { getOrgIdByName } from "../helpers/api";
import { testApiUrl } from "../api-url";
// Adjust this base URL to match whichever environment the test config points at.

async function navigateToOrgLevelSensitivityLabelPermissions(page: Page) {
    await page.locator('a[href="/organization_management"]').click();
    await page.getByText('Roles & Permissions').click();
    await page.getByRole('button', { name: 'User User role with limited' }).click();
    await page.getByText('Sensitivity Labels', { exact: true }).click();
}

test.describe("Roles & Permissions", () => {
    test.use({
        actingUser: orgAdminA,
        actingOrg: ORGS.orgA,
        actingProject: PROJECTS.projectX,
    });

    let uniqueLabelName: string;
    let createdLabelId: number;
    let orgId: string;

    test.beforeAll(async ({ request }, testInfo) => {
        orgId = await getOrgIdByName(request, ORGS.orgA.name);
        uniqueLabelName = `Test SL-${testInfo.testId}`;

        const createResponse = await request.post(
        testApiUrl(`/organizations/${orgId}/labels`),
        {
            data: {
                name: uniqueLabelName,
                description: "Created by Playwright test - safe to delete",
            },
        },
    );

        expect(createResponse.ok()).toBeTruthy();
        const created = await createResponse.json();
        createdLabelId = created.id;
    });

    test.afterAll(async ({ request }) => {
        if (!createdLabelId) return;

        const deleteResponse = await request.delete(
            testApiUrl(`/organizations/${orgId}/labels/${createdLabelId}`),
        );

        expect(deleteResponse.ok()).toBeTruthy();
    });

    test.beforeEach(async ({ page }) => {
        await expect(page).toHaveURL(/\/project\/\d+/);
        await navigateToOrgLevelSensitivityLabelPermissions(page);
    });
});