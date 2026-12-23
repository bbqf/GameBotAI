import { expect, test, type Page } from '@playwright/test';
import { mockMonitoringApi } from './helpers/monitoringMock';
import { mockQueuesApi } from './helpers/queuesMock';

/**
 * Feature 239: each navigation control opens the main view of its target. All API routes are mocked.
 */
const topTab = (page: Page, name: string) => page.getByRole('navigation', { name: 'Primary Navigation' }).getByRole('tab', { name, exact: true });

test.describe('Tabs open their main view (desktop)', () => {
  test.beforeEach(async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 });
  });

  test('a queue detail does not stay after a visit to another tab, also after a reload', async ({ page }) => {
    await mockQueuesApi(page);
    await page.goto('/?area=queues');
    await page.getByRole('button', { name: 'PNS Daily', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'PNS Daily', level: 2 })).toBeVisible();

    await topTab(page, 'Alerts').click();
    await topTab(page, 'Queues').click();
    await expect(page.locator('table.queues-table')).toBeVisible();

    await page.getByRole('button', { name: 'PNS Daily', exact: true }).click();
    await topTab(page, 'Queues').click();
    await expect(page.locator('table.queues-table')).toBeVisible();
    await page.reload();
    await expect(page.locator('table.queues-table')).toBeVisible();
  });

  test('a monitor detail does not stay, and the address has no session', async ({ page }) => {
    await mockMonitoringApi(page);
    await page.goto('/?area=monitoring');
    await page.getByTestId('session-row-a').click();
    await expect(page.getByTestId('monitoring-detail')).toBeVisible();

    await topTab(page, 'Monitor').click();
    await expect(page.locator('table.session-list')).toBeVisible();
    expect(page.url()).not.toContain('session=');

    await page.getByTestId('session-row-a').click();
    await topTab(page, 'Alerts').click();
    await topTab(page, 'Monitor').click();
    await expect(page.locator('table.session-list')).toBeVisible();
  });

  test('each sub-tab and Settings entry shows its main view', async ({ page }) => {
    await mockQueuesApi(page);
    await page.goto('/?area=queues');
    await topTab(page, 'Authoring').click();
    const authoring = page.getByRole('navigation', { name: 'Authoring Navigation' });
    await expect(authoring.getByRole('tab', { name: 'Sequences' })).toHaveAttribute('aria-selected', 'true');
    for (const name of ['Commands', 'Games', 'Images', 'Backup & Restore', 'Sequences']) {
      await authoring.getByRole('tab', { name, exact: true }).click();
      await expect(authoring.getByRole('tab', { name, exact: true })).toHaveAttribute('aria-selected', 'true');
    }

    await topTab(page, 'Settings').click();
    const settings = page.getByRole('navigation', { name: 'Settings Navigation' });
    await expect(settings.getByRole('tab', { name: 'Emulators' })).toHaveAttribute('aria-selected', 'true');
    for (const name of ['Game install', 'Account backups', 'Gamepacks', 'Execution logs', 'Alert settings', 'Execution', 'Configuration', 'Update', 'Emulators']) {
      await settings.getByRole('tab', { name, exact: true }).click();
      await expect(settings.getByRole('tab', { name, exact: true })).toHaveAttribute('aria-selected', 'true');
    }
  });
});
