import { expect, test, Page } from '@playwright/test';
import { mockMonitoringApi } from './helpers/monitoringMock';

/**
 * Feature 204: the desktop Monitoring list and detail page. A jsdom test cannot measure layout, so this test runs in
 * a real browser. All API routes are mocked. A tolerance of 1 px applies.
 */
const near = (actual: number, expected: number) => expect(Math.abs(actual - expected)).toBeLessThanOrEqual(1);

const headerWidth = async (page: Page, name: string) => {
  const box = await page.locator('table.session-list th', { hasText: new RegExp(`^${name}$`, 'i') }).boundingBox();
  return box!.width;
};

test.describe('Monitoring layout (desktop)', () => {
  test.beforeEach(async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 });
  });

  test('list has fixed column widths, row heights, chips, and marks', async ({ page }) => {
    await mockMonitoringApi(page);
    await page.goto('/?area=monitoring');
    const rows = page.locator('[data-testid^="session-row-"]');
    await expect(rows).toHaveCount(3);

    near(await headerWidth(page, 'State'), 132);
    near(await headerWidth(page, 'Activity'), 360);
    for (const name of ['Device', 'Queue', 'Sequence', 'Actions']) {
      await expect(page.getByRole('columnheader', { name, exact: true })).toHaveCount(0);
    }
    for (let i = 0; i < 3; i += 1) near((await rows.nth(i).boundingBox())!.height, 56);

    const chips = page.getByTestId('session-state');
    await expect(chips.nth(0)).toHaveText('Live');
    await expect(chips.nth(0)).toHaveClass(/ui-chip--done/);
    await expect(chips.nth(1)).toHaveText('No answer');
    await expect(chips.nth(1)).toHaveClass(/ui-chip--failed/);

    // The queue name shows one time, below the title. The activity is the current work.
    await expect(page.getByTestId('session-row-a').getByText('Farm gold')).toHaveCount(1);
    await expect(page.getByTestId('session-row-a').getByTestId('session-activity')).toHaveText('Daily rewards');
    await expect(page.getByTestId('session-row-b').getByTestId('session-activity')).toHaveText('No queue');
    // The mark is the shared chip with a dot (rule S1), and the chip is not cut.
    const mark = page.getByTestId('session-row-c').getByTestId('queue-check-chip');
    await expect(mark).toHaveText('Queue check failed');
    await expect(mark).toHaveClass(/ui-chip--failed/);
    await expect(mark.locator('.ui-chip__dot')).toHaveCount(1);
    const cell = page.getByTestId('session-row-c').getByTestId('session-activity');
    expect(await cell.evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
  });

  test('opens the detail page with the picture and the card, and Back shows the list', async ({ page }) => {
    await mockMonitoringApi(page);
    await page.goto('/?area=monitoring');
    await page.getByTestId('session-row-a').click();
    const detail = page.getByTestId('monitoring-detail');
    await expect(detail).toBeVisible();
    await expect(page.locator('table.session-list')).toHaveCount(0);

    const side = await page.locator('.ui-detail-side').boundingBox();
    near(side!.width, 320);
    const picture = await page.getByTestId('monitoring-screenshot').boundingBox();
    expect(picture!.x + picture!.width).toBeLessThanOrEqual(side!.x + 1);
    await expect(detail.getByText('Farm gold')).toBeVisible();
    await expect(page.getByTestId('monitoring-sequence')).toHaveText('Daily rewards');

    await page.getByRole('button', { name: 'Back' }).click();
    await expect(page.locator('table.session-list')).toBeVisible();
  });

  test('restart dialog: cancel sends nothing, restart sends one call', async ({ page }) => {
    const state = await mockMonitoringApi(page);
    await page.goto('/?area=monitoring');
    await page.getByTestId('session-row-a').click();

    await page.getByRole('button', { name: 'Restart emulator' }).click();
    const dialog = page.getByRole('dialog', { name: 'Restart emulator Device A?' });
    await expect(dialog).toBeVisible();
    await expect(page.getByTestId('restart-queue-warning')).toContainText('Queue Farm gold uses this emulator');
    await dialog.getByRole('button', { name: 'Cancel' }).click();
    expect(state.calls.filter((c) => c.startsWith('POST'))).toHaveLength(0);

    await page.getByRole('button', { name: 'Restart emulator' }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Restart', exact: true }).click();
    await expect(page.getByTestId('restart-status')).toContainText('Restarting: stopping and starting the emulator');
    expect(state.calls.filter((c) => c.startsWith('POST'))).toHaveLength(1);
  });

  test('restart is off when it is not available', async ({ page }) => {
    await mockMonitoringApi(page);
    await page.goto('/?area=monitoring');
    await page.getByTestId('session-row-c').click();
    await expect(page.getByRole('button', { name: 'Restart emulator' })).toBeDisabled();
    await expect(page.getByTestId('restart-unavailable')).toContainText('Restart is not available for this session.');
    await expect(page.getByTestId('restart-unavailable')).toContainText('The emulator is not an LDPlayer instance.');
  });
});

test.describe('Monitoring long sequence name (desktop, feature 239)', () => {
  test('does not make the row higher', async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 });
    await mockMonitoringApi(page);
    await page.route('**/api/sessions/monitoring', (route) => route.fulfill({
      json: { sessions: [{
        id: 'a', name: 'Device A', gameId: 'pns', deviceSerial: 'emulator-5554', state: 'live', reason: null,
        ownerQueueId: 'q1', ownerQueueName: 'Farm gold', currentSequenceName: 'Very long sequence name '.repeat(8),
        ownerQueueDeviceLiveness: 'live', restartAvailable: true, restartUnavailableReason: null,
        startedAtUtc: '2026-11-27T08:00:00Z'
      }] }
    }));
    await page.goto('/?area=monitoring');
    await expect(page.getByTestId('session-row-a')).toContainText('Very long sequence name');
    near((await page.getByTestId('session-row-a').boundingBox())!.height, 56);
  });
});
