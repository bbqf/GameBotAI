import { expect, test } from '@playwright/test';
import type { Page } from '@playwright/test';
import { mockSettingsApi } from './helpers/settingsMock';

/**
 * Feature 212 (contract S7): the phone pages of Configuration, Gamepacks, and Update. They run against the built UI at
 * 360 x 640. A jsdom test cannot measure layout. All API routes are mocked.
 */
const TOLERANCE = 1;

const noSidewaysScroll = async (page: Page) => {
  const metrics = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    clientWidth: document.documentElement.clientWidth,
  }));
  expect(metrics.scrollWidth).toBeLessThanOrEqual(metrics.clientWidth);
};

/** Every visible, enabled control is at least 44 x 44 px. */
const tapTargetsAreBigEnough = async (page: Page) => {
  const small = await page.evaluate(() => {
    const selector = 'button, a[href], [role="tab"], [role="switch"], select';
    const result: string[] = [];
    document.querySelectorAll<HTMLElement>(selector).forEach((el) => {
      const style = getComputedStyle(el);
      if (style.display === 'none' || style.visibility === 'hidden') return;
      const rect = el.getBoundingClientRect();
      if (rect.width === 0 && rect.height === 0) return;
      // The switch keeps its track size. Its hit area is its row (min-height 44 px) and the ::after area (see ui.css).
      if (el.getAttribute('role') === 'switch' && (el.closest('.ui-toggle')?.getBoundingClientRect().height ?? 0) >= 43.5) return;
      if (rect.width < 43.5 || rect.height < 43.5) {
        result.push(`${el.tagName.toLowerCase()} "${(el.textContent ?? el.getAttribute('aria-label') ?? '').trim().slice(0, 30)}" ${Math.round(rect.width)}x${Math.round(rect.height)}`);
      }
    });
    return result;
  });
  expect(small, `Small tap targets: ${small.join('; ')}`).toEqual([]);
};

const open = async (page: Page, area: string) => {
  await mockSettingsApi(page);
  await page.goto(`/?area=${area}`);
};

test.describe('Settings pages on the phone', () => {
  test('S7: Configuration has the app bar back arrow, 64 px rows, and a full-page edit panel', async ({ page }) => {
    await open(page, 'configuration');

    await expect(page.getByRole('heading', { name: 'Configuration', level: 1 })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Back', exact: true })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Connection', level: 3 })).toBeVisible();
    const rows = page.locator('.config-param-row');
    await expect(rows).toHaveCount(7);
    const box = (await rows.first().boundingBox())!;
    expect(Math.abs(box.height - 64)).toBeLessThanOrEqual(TOLERANCE);
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);

    await page.getByRole('button', { name: 'Edit GAMEBOT_TESSERACT_LANG' }).click();
    const panel = page.getByRole('dialog', { name: 'Edit GAMEBOT_TESSERACT_LANG' });
    await expect(panel).toBeVisible();
    // The panel is a full page: the other cards are hidden, and the footer bar holds Cancel and Apply (last).
    await expect(page.getByRole('heading', { name: 'Connection', level: 3 })).toBeHidden();
    await expect(panel.getByRole('button', { name: 'Back' })).toBeVisible();
    await expect(panel.locator('.ui-footer-bar').getByRole('button').last()).toHaveText('Apply');
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);
  });

  test('S7: Gamepacks has 64 px rows with the main action and the menu', async ({ page }) => {
    await open(page, 'gamepacks');

    const rows = page.locator('.ui-list__phone-row');
    await expect(rows).toHaveCount(3);
    const box = (await rows.first().boundingBox())!;
    expect(Math.abs(box.height - 64)).toBeLessThanOrEqual(TOLERANCE);
    await expect(page.getByRole('button', { name: 'Update alpha 1.2.0' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'More actions for alpha' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Refresh' })).toBeVisible();
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);
  });

  test('S7: Update has the footer bar with Check and Install', async ({ page }) => {
    await open(page, 'update');

    await expect(page.getByRole('heading', { name: 'Update', level: 1 })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Back', exact: true })).toBeVisible();
    const footer = page.locator('.ui-footer-bar');
    await expect(footer).toBeVisible();
    const buttons = footer.getByRole('button');
    await expect(buttons.first()).toHaveText('Check');
    await expect(buttons.last()).toHaveText('Install 1.13.0');
    await expect(page.locator('.ui-page-header__actions')).toHaveCount(0);
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);
  });

  for (const area of ['configuration', 'gamepacks', 'update']) {
    for (const width of [320, 360, 390]) {
      test(`S7: ${area} has no sideways scroll at ${width} px`, async ({ page }) => {
        await page.setViewportSize({ width, height: 640 });
        await open(page, area);
        await page.waitForLoadState('networkidle');
        await noSidewaysScroll(page);
      });
    }
  }
});
