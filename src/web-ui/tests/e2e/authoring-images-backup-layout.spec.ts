import { expect, test, Page } from '@playwright/test';
import { mockAuthoringApi } from './helpers/authoringMock';

/**
 * Feature 209: the Images and Backup & Restore pages on the shared UI components. A jsdom test cannot measure
 * layout, so this test runs in a real browser. All API routes are mocked. A tolerance of 1 px applies.
 */
const near = (actual: number, expected: number, tolerance = 1) =>
  expect(Math.abs(actual - expected)).toBeLessThanOrEqual(tolerance);

const LONG_ID = `long-image-id-${'x'.repeat(120)}`;
const IMAGE_IDS = ['zeta-shield', 'Alpha-gold', 'gold-coin', 'beta-key', LONG_ID];

const open = async (page: Page, tab: 'Images' | 'Backup & Restore', viewport = { width: 1280, height: 800 }) => {
  await page.setViewportSize(viewport);
  const state = await mockAuthoringApi(page);
  state.imageIds = [...IMAGE_IDS];
  await page.goto('/');
  await page.getByRole('tab', { name: 'Authoring' }).click();
  await page.getByRole('tab', { name: tab }).click();
  if (tab === 'Images') await expect(page.locator('[data-testid^="image-row-"]')).toHaveCount(IMAGE_IDS.length);
  else await expect(page.getByRole('radiogroup', { name: 'Mode' })).toBeVisible();
  return state;
};

const noSidewaysScroll = async (page: Page) => {
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  expect(overflow).toBeLessThanOrEqual(0);
};

const restoreFile = { name: 'backup.zip', mimeType: 'application/zip', buffer: Buffer.from('zip') };

test.describe('Images layout (desktop)', () => {
  test('I-01, I-02, I-03: header, filter, rows, thumbnails, and the filter result', async ({ page }) => {
    await open(page, 'Images');
    await expect(page.getByRole('heading', { name: 'Images' })).toBeVisible();
    const buttons = page.locator('.ui-page-header__actions button');
    await expect(buttons).toHaveText(['Refresh', 'Upload image']);
    await expect(buttons.last()).toHaveClass(/ui-button--primary/);

    const filter = (await page.getByLabel('Filter by ID').boundingBox())!;
    const table = (await page.getByRole('table', { name: 'Images table' }).boundingBox())!;
    expect(filter.y + filter.height).toBeLessThanOrEqual(table.y);

    const rows = page.locator('[data-testid^="image-row-"]');
    for (let i = 0; i < IMAGE_IDS.length; i += 1) near((await rows.nth(i).boundingBox())!.height, 56);
    near((await page.locator('table.images-list th').first().boundingBox())!.width, 64);
    const thumbs = page.locator('table.images-list .ui-thumb');
    await expect(thumbs).toHaveCount(IMAGE_IDS.length);
    for (let i = 0; i < IMAGE_IDS.length; i += 1) {
      const box = (await thumbs.nth(i).boundingBox())!;
      near(box.width, 40);
      near(box.height, 40);
      // The cell must not clip the thumbnail.
      const clip = await thumbs.nth(i).evaluate((el) => el.parentElement!.clientWidth - el.getBoundingClientRect().width);
      expect(clip).toBeGreaterThanOrEqual(0);
    }

    await page.getByLabel('Filter by ID').fill('GOLD');
    await expect(rows).toHaveCount(2);
    await expect(page.getByTestId('image-row-Alpha-gold')).toBeVisible();
    await expect(page.getByTestId('image-row-gold-coin')).toBeVisible();
  });

  test('I-04, I-05: a row click opens the detail with a grid and a 320 px column', async ({ page }) => {
    await open(page, 'Images');
    await page.getByTestId('image-row-gold-coin').click();
    await expect(page.getByRole('button', { name: 'Back' })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'gold-coin', level: 2 })).toBeVisible();
    await expect(page.locator('.ui-page-header__actions').getByRole('button', { name: 'Delete' })).toBeVisible();

    const side = page.locator('.ui-detail-grid .ui-detail-side');
    near((await side.boundingBox())!.width, 320);
    await expect(side.getByRole('heading', { name: 'Replace image' })).toBeVisible();
    await expect(side.getByRole('heading', { name: 'Detect' })).toBeVisible();
    const main = page.locator('.ui-detail-grid__main');
    await expect(main.getByRole('heading', { name: 'Preview' })).toBeVisible();
    await expect(main.getByRole('heading', { name: 'Details' })).toBeVisible();
    await expect(page.getByTestId('selected-image-id')).toHaveText('gold-coin');
  });

  test('I-06: delete from the row menu asks, then the list shows the message', async ({ page }) => {
    await open(page, 'Images');
    const more = page.getByRole('button', { name: 'More actions for beta-key' });
    await more.scrollIntoViewIfNeeded();
    await more.click();
    await page.getByRole('menuitem', { name: /Delete/ }).click();
    const dialog = page.getByRole('dialog', { name: 'Delete image beta-key?' });
    await expect(dialog).toBeVisible();
    await dialog.getByRole('button', { name: 'Delete' }).click();
    await expect(page.getByText('Image deleted.')).toBeVisible();
    await expect(page.getByTestId('image-row-beta-key')).toHaveCount(0);
  });

  test('I-06: delete from the detail header asks, then the list shows the message', async ({ page }) => {
    await open(page, 'Images');
    await page.getByTestId('image-row-gold-coin').click();
    await page.locator('.ui-page-header__actions').getByRole('button', { name: 'Delete' }).click();
    const dialog = page.getByRole('dialog', { name: 'Delete image gold-coin?' });
    await dialog.getByRole('button', { name: 'Delete' }).click();
    await expect(page.getByRole('heading', { name: 'Images', level: 2 })).toBeVisible();
    await expect(page.getByText('Image deleted.')).toBeVisible();
  });

  test('I-07: the New image page has two cards and a footer bar', async ({ page }) => {
    await open(page, 'Images');
    await page.getByRole('button', { name: 'Upload image' }).click();
    await expect(page.getByRole('heading', { name: 'New image', level: 2 })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Upload a file' })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Capture from emulator' })).toBeVisible();
    const buttons = page.locator('.ui-footer-bar button');
    await expect(buttons).toHaveText(['Cancel', 'Upload']);
    await page.getByRole('button', { name: 'Upload', exact: true }).click();
    await expect(page.getByText('Enter an image ID.')).toBeVisible();
    await page.getByRole('button', { name: 'Cancel' }).click();
    await expect(page.getByRole('heading', { name: 'Images', level: 2 })).toBeVisible();
  });
});

test.describe('Backup & Restore layout (desktop)', () => {
  test('B-01, B-02, B-03: modes, rows, mixed state, and the footer', async ({ page }) => {
    await open(page, 'Backup & Restore');
    await expect(page.getByRole('heading', { name: 'Backup & Restore', level: 2 })).toBeVisible();
    await expect(page.getByRole('radio', { name: 'Backup' })).toHaveAttribute('aria-checked', 'true');
    await expect(page.getByRole('radio', { name: 'Restore' })).toHaveAttribute('aria-checked', 'false');

    const rows = page.locator('.ui-checklist__row');
    const count = await rows.count();
    expect(count).toBe(8);
    for (let i = 0; i < count; i += 1) near((await rows.nth(i).boundingBox())!.height, 56);
    await expect(page.getByText('0 of 3').first()).toBeVisible();

    const all = page.getByRole('checkbox', { name: 'Select all Commands' });
    await page.getByRole('checkbox', { name: 'Open shop' }).check();
    expect(await all.evaluate((el: HTMLInputElement) => el.indeterminate)).toBe(true);
    await page.getByRole('checkbox', { name: 'Open shop' }).uncheck();

    await expect(page.getByText('0 items selected')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Download backup' })).toBeDisabled();
    await all.check();
    await expect(page.getByText('3 items selected')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Download backup' })).toBeEnabled();
  });

  test('B-04: restore check, footer summary, and the dialog', async ({ page }) => {
    await open(page, 'Backup & Restore');
    await page.getByRole('radio', { name: 'Restore' }).click();
    await page.getByTestId('restore-file-input').setInputFiles(restoreFile);
    await expect(page.getByRole('heading', { name: '2. Check the content' })).toBeVisible();
    await expect(page.getByText('These items exist and will be replaced:')).toBeVisible();
    await expect(page.getByText('209 items · 3 replaced')).toBeVisible();
    await page.locator('.ui-footer-bar').getByRole('button', { name: 'Restore' }).click();
    const dialog = page.getByRole('dialog', { name: 'Restore 209 items?' });
    await expect(dialog).toContainText('3 items will be replaced. You cannot undo this.');
    await dialog.getByRole('button', { name: 'Restore' }).click();
    await expect(page.getByText(/Restore complete: 100 commands, 100 sequences, 9 images restored\./)).toBeVisible();
  });

  test('B-05: the backup selection stays after a mode switch', async ({ page }) => {
    await open(page, 'Backup & Restore');
    await page.getByRole('checkbox', { name: 'Select all Commands' }).check();
    await expect(page.getByText('3 items selected')).toBeVisible();
    await page.getByRole('radio', { name: 'Restore' }).click();
    await expect(page.getByRole('heading', { name: '1. Select a backup file' })).toBeVisible();
    await page.getByRole('radio', { name: 'Backup' }).click();
    await expect(page.getByText('3 items selected')).toBeVisible();
    await expect(page.getByRole('checkbox', { name: 'Select all Commands' })).toBeChecked();
  });
});

test.describe('X-01: no sideways scroll at 1024 x 768', () => {
  const small = { width: 1024, height: 768 };

  test('images list', async ({ page }) => {
    await open(page, 'Images', small);
    await noSidewaysScroll(page);
  });

  test('image detail', async ({ page }) => {
    await open(page, 'Images', small);
    await page.getByTestId('image-row-gold-coin').click();
    await expect(page.getByRole('heading', { name: 'Preview' })).toBeVisible();
    await noSidewaysScroll(page);
  });

  test('image detail of a long id', async ({ page }) => {
    await open(page, 'Images', small);
    await page.getByTestId(`image-row-${LONG_ID}`).click();
    await expect(page.getByRole('heading', { name: 'Preview' })).toBeVisible();
    await noSidewaysScroll(page);
  });

  test('backup and restore', async ({ page }) => {
    await open(page, 'Backup & Restore', small);
    await noSidewaysScroll(page);
    await page.getByRole('radio', { name: 'Restore' }).click();
    await page.getByTestId('restore-file-input').setInputFiles(restoreFile);
    await expect(page.getByRole('heading', { name: '2. Check the content' })).toBeVisible();
    await noSidewaysScroll(page);
  });
});
