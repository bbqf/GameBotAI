import { expect, test } from '@playwright/test';
import type { Page } from '@playwright/test';
import { mockEmulatorsApi } from './helpers/emulatorsMock';

/**
 * Feature 234: the Emulators page on the phone. The level is `full`: one column, controls of at least 44 px, the list as
 * cards, and no horizontal scroll.
 */
const noSidewaysScroll = async (page: Page) => {
  const metrics = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    clientWidth: document.documentElement.clientWidth,
  }));
  expect(metrics.scrollWidth).toBeLessThanOrEqual(metrics.clientWidth);
};

const tapTargetsAreBigEnough = async (page: Page) => {
  const small = await page.evaluate(() => {
    const selector = '.emulators button, .emulators select, .emulators input:not([type=checkbox])';
    const result: string[] = [];
    document.querySelectorAll<HTMLElement>(selector).forEach((el) => {
      const style = getComputedStyle(el);
      if (style.display === 'none' || style.visibility === 'hidden') return;
      const rect = el.getBoundingClientRect();
      if (rect.width === 0 && rect.height === 0) return;
      if (el.getAttribute('role') === 'switch' && (el.closest('.ui-toggle')?.getBoundingClientRect().height ?? 0) >= 43.5) return;
      if (rect.width < 43.5 || rect.height < 43.5) {
        result.push(`${el.tagName.toLowerCase()} "${(el.textContent ?? el.getAttribute('aria-label') ?? '').trim().slice(0, 30)}" ${Math.round(rect.width)}x${Math.round(rect.height)}`);
      }
    });
    return result;
  });
  expect(small, `Small tap targets: ${small.join('; ')}`).toEqual([]);
};

test.describe('Emulators on the phone', () => {
  test('More opens Emulators with a back arrow, and the list is cards', async ({ page }) => {
    await mockEmulatorsApi(page);
    await page.goto('/?area=more');

    await page.getByRole('button', { name: 'Emulators', exact: true }).click();

    await expect(page.getByRole('button', { name: 'Back', exact: true })).toBeVisible();
    await expect(page.getByText('Monday')).toBeVisible();
    await expect(page.getByText('Exo')).toBeVisible();
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);
  });

  test('the settings form is a full page and the controls are big enough', async ({ page }) => {
    await mockEmulatorsApi(page);
    await page.goto('/?area=emulators');

    await page.getByRole('button', { name: 'Settings of Monday' }).click();

    await expect(page.getByLabel('Memory (MB)')).toBeVisible();
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);
  });
});
