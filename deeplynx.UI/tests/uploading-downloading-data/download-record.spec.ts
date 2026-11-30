import { test, expect, Page } from "../fixtures";
import { sysAdmin, ORGS, PROJECTS } from '../deeplynx-config';
import path from "path";
import * as os from 'os';
import * as fs from 'fs';

const FILE_SIZE = Math.round(0.1 * 1024 * 1024 * 1024); // (~102 MB)

async function checkDataSources(page: Page) {
  const dataSourceSelect = page.getByLabel('Data sourceData Sources');
  const selectedText = await dataSourceSelect.locator('option:checked').textContent();

  if (selectedText === 'Data Sources') {
    await dataSourceSelect.selectOption({ index: 1 }); // first real option, skipping the placeholder
  }
}

async function checkStorageDestinations(page: Page) {
  const storageSelect = page.getByLabel('Storage DestinationObject');
  const selectedText = await storageSelect.locator('option:checked').textContent();

  if (selectedText === 'Object storages') {
    await storageSelect.selectOption({ index: 1 }); // first real option, skipping the placeholder
  }
}

async function checkDataSourcesAndStorageDestinations(page: Page) {
  const dataSourceBox = page.locator('span').filter({ hasText: 'Data source' }).first();
  const storageDestinationBox = page.locator('span').filter({ hasText: 'Storage Destination' }).first();
  try {
    await expect(dataSourceBox.locator('.size-6.text-success')).toBeVisible({ timeout: 3000 });
  } catch {
    await checkDataSources(page);
  }
  try {
    await expect(storageDestinationBox.locator('.size-6.text-success')).toBeVisible({ timeout: 3000 });
  } catch {
    await checkStorageDestinations(page);
  }
}

test.describe("Download an uploaded file", () => {
  test.use({ actingUser: sysAdmin, actingOrg: ORGS.orgA, actingProject: PROJECTS.projectX });
  let filePath: string;

  test.beforeEach(async ({ page }) => {
    // Create the file locally
    filePath = path.join(os.tmpdir(), 'uploaded-test-file');

    if (!fs.existsSync(filePath) || fs.statSync(filePath).size !== FILE_SIZE) {
      await fs.promises.writeFile(filePath, Buffer.alloc(1));
      await fs.promises.truncate(filePath, FILE_SIZE);
    }
  });

  test.afterAll(async () => {
    if (fs.existsSync(filePath)) {
      fs.unlinkSync(filePath);
    }
  });

  test("downloads an uploaded file", async ({ page }) => {
    test.setTimeout(120_000); // 1GB transfer can exceed 60s

    // Upload a file
    await page.getByTestId("nav-upload-center").click();
    await page.waitForURL(/\/upload_center/);
    await expect(page.getByRole("heading", { name: "Upload Center" })).toBeVisible();
    await checkDataSourcesAndStorageDestinations(page);

    await page.getByRole('button', { name: 'File Upload Drag and Drop Area and Button' }).click();
    await page.locator('input[type="file"]').setInputFiles(filePath);
    await page.getByRole('button', { name: 'Upload' }).last().click();
    await expect(page.getByText('File uploaded successfully!', { exact: true }))
      .toBeVisible({ timeout: 30_000 });

    await page.getByTestId("nav-project-dashboard").click();
    await page.waitForURL(/\/project/);
    await expect(page.getByRole("heading", { name: "PROJECT Overview" })).toBeVisible();

    const fileList = page.getByRole('list').filter({ hasText: 'uploaded-test-fileClass' });
    await fileList.getByRole('listitem').first().click();

    const downloadBtn = page.getByTestId('download-file-btn');
    await expect(downloadBtn).toBeEnabled();

    const downloadEvent = page.waitForEvent('download', { timeout: 115_000 }).catch(() => null);
    const toast = page.getByText(/download started/i); 

    await downloadBtn.click();

    const download = await Promise.race([
      downloadEvent,
      toast.waitFor({ state: 'visible', timeout: 115_000 }).then(() => null),
    ]);

    if (download) {
      const path = await download.path();
      expect(path).toBeTruthy();
      const stats = fs.statSync(path!);
      expect(stats.size).toBe(FILE_SIZE);
    } else {
      await expect(toast).toBeVisible();

      await page.waitForResponse(
        (res) => /presign|download|signed/i.test(res.url()) && res.status() === 200,
        { timeout: 115_000 },
      );
    }

    // Do NOT navigate away here — the test ending will close the page,
    // but only after the awaits above have resolved.
  });
});