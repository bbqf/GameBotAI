import { expect, test, Page } from '@playwright/test';
import { LONG_NAME, mockQueuesApi } from './helpers/queuesMock';

/**
 * Feature 210 (contract D-01 to D-13): the layout of the queue detail page, the entry side panel, and the settings page.
 * A jsdom test cannot measure layout, so these checks run in a real browser. All API routes are mocked.
 */
const openDetail = async (page: Page, name: string, width = 1280, height = 800) => {
  await page.setViewportSize({ width, height });
  const state = await mockQueuesApi(page);
  await page.goto('/?area=queues');
  await page.getByRole('button', { name, exact: true }).click();
  await expect(page.getByRole('heading', { name, level: 2 })).toBeVisible();
  return state;
};

test.describe('Queue detail page (desktop)', () => {
  test('D-01 and D-02: the header of a stopped queue and the menu', async ({ page }) => {
    await openDetail(page, 'PNS Daily');

    await expect(page.getByRole('button', { name: 'Back', exact: true })).toBeVisible();
    await expect(page.getByRole('status', { name: 'Status: Stopped' })).toBeVisible();
    const settings = (await page.getByRole('button', { name: 'Settings', exact: true }).boundingBox())!;
    const start = (await page.getByRole('button', { name: 'Start', exact: true }).boundingBox())!;
    expect(start.x).toBeGreaterThan(settings.x);
    await expect(page.getByRole('button', { name: 'Start', exact: true })).toHaveClass(/ui-button--primary/);

    await page.getByRole('button', { name: 'More actions for PNS Daily' }).click();
    const items = await page.getByRole('menuitem').allTextContents();
    expect(items).toEqual(['Duplicate', 'Reload from template', 'Unlink game', 'Delete']);
    await expect(page.getByRole('menuitem', { name: 'Delete' })).toHaveClass(/ui-menu__item--danger/);
  });

  test('D-03: the right column is 320 px wide and holds the cards Queue and Template', async ({ page }) => {
    await openDetail(page, 'PNS Daily');

    const side = page.locator('.ui-detail-side');
    const box = (await side.boundingBox())!;
    expect(Math.abs(box.width - 320)).toBeLessThanOrEqual(1);
    await expect(side.getByRole('region', { name: 'Queue', exact: true })).toBeVisible();
    await expect(side.getByRole('region', { name: 'Queue templates' })).toBeVisible();
  });

  test('D-04 and D-05: five group titles, the drop zone text, 56 px rows, and the row controls', async ({ page }) => {
    await openDetail(page, 'PNS Daily');

    const sequences = page.getByRole('region', { name: 'Sequences', exact: true });
    await expect(sequences.getByRole('heading', { level: 4 })).toHaveText(['Start of execution', 'Before each run', 'Once per run', 'Scheduled', 'After every step']);
    await expect(sequences.getByText('Drop a sequence here.')).toHaveCount(2);
    const rows = page.getByTestId('queue-entry');
    await expect(rows).toHaveCount(4);
    for (let i = 0; i < 4; i += 1) {
      const box = (await rows.nth(i).boundingBox())!;
      expect(Math.abs(box.height - 56)).toBeLessThanOrEqual(1);
    }
    const first = rows.first();
    await expect(first.getByRole('switch')).toBeVisible();
    await expect(first.getByRole('button', { name: 'Edit Collect rewards' })).toBeVisible();
    await expect(first.getByRole('button', { name: 'More actions for Collect rewards' })).toBeVisible();
    await expect(first.getByRole('button', { name: 'Run next Collect rewards' })).toBeVisible();
    await expect(page.getByRole('button', { name: /^Entry settings for/ })).toHaveCount(0);
  });

  test('D-06 and D-07: Edit opens the side panel, Apply moves the entry to Scheduled, Cancel keeps it', async ({ page }) => {
    await openDetail(page, 'PNS Daily');

    await page.getByRole('button', { name: 'Edit Collect rewards' }).click();
    const panel = page.getByRole('dialog', { name: 'Edit Collect rewards' });
    await expect(panel).toBeVisible();
    const box = (await panel.boundingBox())!;
    expect(Math.abs(box.width - 480)).toBeLessThanOrEqual(1);
    await expect(page.getByTestId('queue-entry').first()).toHaveClass(/queue-entry-row--selected/);
    // The name of the row stays visible, left of the panel.
    const name = (await page.getByTestId('queue-entry').first().locator('.queue-entry-row__name').boundingBox())!;
    expect(name.x + name.width).toBeLessThanOrEqual(box.x);
    await expect(panel.getByRole('button', { name: 'Cancel' })).toBeVisible();

    await panel.getByLabel('Schedule type for Collect rewards').selectOption('Timer');
    await panel.getByLabel('Timer time for Collect rewards').fill('14:00');
    await panel.getByRole('button', { name: 'Cancel' }).click();
    await expect(panel).toHaveCount(0);
    await expect(page.getByRole('region', { name: 'Once per run' }).getByTitle('Collect rewards', { exact: true })).toBeVisible();

    await page.getByRole('button', { name: 'Edit Collect rewards' }).click();
    await panel.getByLabel('Schedule type for Collect rewards').selectOption('Timer');
    await panel.getByLabel('Timer time for Collect rewards').fill('14:00');
    await panel.getByRole('button', { name: 'Apply' }).click();
    const scheduled = page.getByRole('region', { name: 'Scheduled', exact: true });
    await expect(scheduled.getByTitle('Collect rewards', { exact: true })).toBeVisible();
    await expect(scheduled.getByTestId('schedule-summary').filter({ hasText: 'Daily at 14:00' })).toHaveCount(1);
  });

  test('D-08 and D-09: the settings page has the cards, the switches, and the footer; a switch hides its field', async ({ page }) => {
    await openDetail(page, 'PNS Daily');
    await page.getByRole('button', { name: 'Settings', exact: true }).click();

    await expect(page.getByRole('heading', { name: 'Settings · PNS Daily', level: 2 })).toBeVisible();
    for (const title of ['General', 'Run', 'Emulator instance and recovery']) {
      await expect(page.getByRole('heading', { name: title, level: 3 })).toBeVisible();
    }
    for (const name of ['Cycle execution', 'Pause game when idle', 'Smart scheduling', 'Resume after service restart']) {
      await expect(page.getByRole('switch', { name })).toBeVisible();
    }
    const cancel = (await page.getByRole('button', { name: 'Cancel', exact: true }).boundingBox())!;
    const save = (await page.getByRole('button', { name: 'Save', exact: true }).boundingBox())!;
    expect(save.x).toBeGreaterThan(cancel.x);

    await expect(page.getByLabel('Idle threshold seconds')).toBeVisible();
    await page.getByRole('switch', { name: 'Pause game when idle' }).click();
    await expect(page.getByLabel('Idle threshold seconds')).toHaveCount(0);
  });

  test('D-10: "Create queue" opens "New queue" with an editable Emulator and no Game field', async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 });
    await mockQueuesApi(page);
    await page.goto('/?area=queues');
    await page.getByRole('button', { name: 'Create queue' }).click();

    await expect(page.getByRole('heading', { name: 'New queue', level: 2 })).toBeVisible();
    await expect(page.getByLabel('Emulator *')).toBeEnabled();
    await expect(page.getByLabel('Game', { exact: true })).toHaveCount(0);
  });

  test('D-11: a running queue shows the chip, Settings, Pause, Stop, the Now running card, and the running row', async ({ page }) => {
    await openDetail(page, 'Running Queue');

    await expect(page.getByRole('status', { name: 'Status: Running' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Settings', exact: true })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Pause', exact: true })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Stop', exact: true })).toBeVisible();
    const now = (await page.getByRole('region', { name: 'Now running' }).boundingBox())!;
    const sequences = (await page.getByRole('region', { name: 'Sequences', exact: true }).boundingBox())!;
    expect(now.y).toBeLessThan(sequences.y);
    await expect(page.locator('.queue-entry-row--running')).toHaveCount(1);
  });

  test('D-12: no sideways scroll at 1024 x 768 on the detail page and the settings page', async ({ page }) => {
    await openDetail(page, 'PNS Daily', 1024, 768);
    const overflows = () => page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth);
    expect(await overflows()).toBe(false);
    await page.getByRole('button', { name: 'Settings', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'Settings · PNS Daily', level: 2 })).toBeVisible();
    expect(await overflows()).toBe(false);
  });

  test('D-13: a queue name of 200 characters makes a header title of one line with an ellipsis', async ({ page }) => {
    await openDetail(page, LONG_NAME);

    const title = page.locator('.queue-detail-page .ui-page-header__title');
    const box = (await title.boundingBox())!;
    expect(box.height).toBeLessThan(40);
    const clipped = await title.evaluate((el) => el.scrollWidth > el.clientWidth && getComputedStyle(el).textOverflow === 'ellipsis');
    expect(clipped).toBe(true);
  });
});
