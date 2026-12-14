import { expect, test } from '@playwright/test';
import type { Page } from '@playwright/test';
import { mockGameInstallApi } from './helpers/gameInstallMock';

/**
 * Feature 230: the Game install page on the phone (360 x 640). The level is `full`: one column, controls of at least
 * 44 px, and no horizontal scroll, also in the sign-in step, the risk warning, and Advanced.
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
    const selector = '.game-install button, .game-install select, .game-install summary, .game-install input';
    const result: string[] = [];
    document.querySelectorAll<HTMLElement>(selector).forEach((el) => {
      const style = getComputedStyle(el);
      if (style.display === 'none' || style.visibility === 'hidden') return;
      if (el instanceof HTMLInputElement && (el.type === 'checkbox' || el.type === 'radio')) {
        // A check box is inside its label row. The row is the hit area.
        const row = el.closest('label');
        if ((row?.getBoundingClientRect().height ?? 0) >= 43.5) return;
      }
      const rect = el.getBoundingClientRect();
      if (rect.width === 0 && rect.height === 0) return;
      if (rect.width < 43.5 || rect.height < 43.5) {
        result.push(`${el.tagName.toLowerCase()}[${el.getAttribute('type') ?? ''}][${el.getAttribute('aria-label') ?? el.closest('label')?.textContent?.trim().slice(0, 20) ?? ''}][row ${Math.round(el.closest('label')?.getBoundingClientRect().height ?? 0)}] "${(el.textContent ?? el.getAttribute('aria-label') ?? '').trim().slice(0, 30)}" ${Math.round(rect.width)}x${Math.round(rect.height)}`);
      }
    });
    return result;
  });
  expect(small, `Small tap targets: ${small.join('; ')}`).toEqual([]);
};

test.describe('Game install on the phone', () => {
  test('More opens Game install with a back arrow', async ({ page }) => {
    await mockGameInstallApi(page);
    await page.goto('/?area=more');

    await page.getByRole('button', { name: /Game install/ }).click();

    expect(page.url()).toContain('area=game-install');
    await expect(page.getByRole('button', { name: 'Back', exact: true })).toBeVisible();
    await expect(page.getByRole('region', { name: 'Install the game' })).toBeVisible();
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);
  });

  test('the sign-in step fits the screen', async ({ page }) => {
    await mockGameInstallApi(page);
    await page.goto('/?area=game-install&gameId=g1');

    await page.getByRole('button', { name: 'Install the game' }).click();

    await expect(page.getByRole('region', { name: 'Sign in to Google' })).toBeVisible();
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);
  });

  test('the risk warning fits the screen', async ({ page }) => {
    await mockGameInstallApi(page);
    await page.goto('/?area=game-install&gameId=g1');

    await page.getByText('Other ways to install').click();
    await page.getByRole('button', { name: 'Install without Google' }).click();

    await expect(page.getByRole('alertdialog', { name: 'Warning about the game file' })).toBeVisible();
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);
  });

  test('Advanced fits the screen with a long source name', async ({ page }) => {
    await mockGameInstallApi(page);
    await page.goto('/?area=game-install&gameId=g1');

    await page.locator('details.game-install-advanced summary').click();
    await expect(page.getByRole('button', { name: 'Delete Own mirror with a long name for the phone' })).toBeVisible();
    await noSidewaysScroll(page);
    await tapTargetsAreBigEnough(page);
  });
});
