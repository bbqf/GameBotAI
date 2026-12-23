import { expect, test } from '@playwright/test';
import { mockQueuesApi } from './helpers/queuesMock';

/**
 * Feature 239: from a running queue to its emulator and back. All API routes are mocked.
 */
const session = {
  id: 'session-q2', name: 'Device A', gameId: 'pns', deviceSerial: 'emulator-5558', state: 'live', reason: null,
  ownerQueueId: 'q2', ownerQueueName: 'Running Queue', currentSequenceName: 'Collect rewards',
  ownerQueueDeviceLiveness: 'live', restartAvailable: true, restartUnavailableReason: null,
  startedAtUtc: '2026-11-27T08:00:00Z'
};

test.describe('Device link (desktop)', () => {
  test('opens the emulator of the queue and goes back, with the mouse and with the keyboard', async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 });
    await mockQueuesApi(page);
    await page.route('**/api/sessions/monitoring', (route) => route.fulfill({ json: { sessions: [session] } }));
    await page.goto('/?area=queues');
    await page.getByRole('button', { name: 'Running Queue', exact: true }).click();
    const link = page.getByRole('link', { name: 'emulator-5558, open the monitor of this emulator' });
    await expect(link).toHaveAttribute('href', '?area=monitoring&session=session-q2&fromQueue=q2');

    await link.click();
    await expect(page.getByTestId('monitoring-detail')).toBeVisible();
    expect(page.url()).toContain('fromQueue=q2');

    await page.getByRole('button', { name: 'Back', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'Running Queue', level: 2 })).toBeVisible();

    await link.focus();
    await page.keyboard.press('Enter');
    await expect(page.getByTestId('monitoring-detail')).toBeVisible();
  });
});
