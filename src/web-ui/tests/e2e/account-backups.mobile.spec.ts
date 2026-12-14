import { expect, test } from '@playwright/test';
import type { Page } from '@playwright/test';
import { mockAccountBackupsApi } from './helpers/accountBackupsMock';

/**
 * Feature 231: the Account backups page on the phone. The level is `full`: one column, controls of at least 44 px, the
 * list as cards, and no horizontal scroll, also in the dialogs.
 */
const noSidewaysScroll = async (page: Page) => {
  const metrics = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    clientWidth: document.documentElement.clientWidth,
  }));
  expect(metrics.scrollWidth).toBeLessThanOrEqual(metrics.clientWidth);
};

/** Every visible, enabled control of the page content is at least 44 x 44 px. */
const tapTargetsAreBigEnough = async (page: Page) => {
  const small = await page.evaluate(() => {
    const selector = '.account-backups button, .account-backups select, .account-backups summary, .account-backups input:not([type=file]), .account-backups__import';
    const result: string[] = [];
    document.querySelectorAll<HTMLElement>(selector).forEach((el) => {
      const style = getComputedStyle(el);
      if (style.display === 'none' || style.visibility === 'hidden') return;
      const rect = el.getBoundingClientRect();
      if (rect.width === 0 && rect.height === 0) return;
      if (rect.width < 43.5 || rect.height < 43.5) {
        result.push(`${el.tagName.toLowerCase()} "${(el.textContent ?? el.getAttribute('aria-label') ?? '').trim().slice(0, 30)}" ${Math.round(rect.width)}x${Math.round(rect.height)}`);
      }
    });
    return result;
  });
  expect(small, `Small tap targets: ${small.join('; ')}`).toEqual([]);
};

test.describe('Account backups on the phone', () => {
  test('More opens Account backups with a back arrow, and the list is cards', async ({ page }) => {
    await mockAccountBackupsApi(page);
    await page.goto('/?area=more');

    await page.getByRole('button', { name: /Account backups/ }).click();

    expect(page.url()).toContain('area=account-backups');
    await expect(page.getByRole('button', { name: 'Back', exact: true })).toBeVisible();
    await expect(page.getByRole('region', { name: 'Back up an account' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Restore Main account' })).toBeVisible();
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);
  });

  test('the restore dialog and the root question fit the screen', async ({ page }) => {
    await mockAccountBackupsApi(page);
    await page.goto('/?area=account-backups');

    await page.getByRole('button', { name: 'Restore Main account' }).click();
    const dialog = page.getByRole('dialog', { name: 'Restore Main account' });
    await dialog.getByRole('combobox', { name: 'Target emulator' }).selectOption({ index: 2 });
    await expect(dialog.getByText(/will be replaced/)).toBeVisible();
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);

    await dialog.getByRole('button', { name: 'Cancel' }).click();
    await page.getByRole('combobox', { name: 'Game', exact: true }).selectOption('g1');
    await page.getByRole('combobox', { name: 'Emulator', exact: true }).selectOption({ label: 'Monday' });
    await page.getByRole('button', { name: 'Back up' }).click();
    await expect(page.getByText(/GameBot must restart Monday two times/)).toBeVisible();
    await noSidewaysScroll(page);
  });
});
