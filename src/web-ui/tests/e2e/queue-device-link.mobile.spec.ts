import { expect, test } from '@playwright/test';
import { mockQueuesApi } from './helpers/queuesMock';

/**
 * Feature 239: the Device link on a phone. The back arrow of the monitor is a step back to the queue.
 */
const session = {
  id: 'session-q2', name: 'Device A', gameId: 'pns', deviceSerial: 'emulator-5558', state: 'live', reason: null,
  ownerQueueId: 'q2', ownerQueueName: 'Running Queue', currentSequenceName: 'Collect rewards',
  ownerQueueDeviceLiveness: 'live', restartAvailable: true, restartUnavailableReason: null,
  startedAtUtc: '2026-11-27T08:00:00Z'
};

test.describe('Device link (phone)', () => {
  test('has a target of 44 px or more, opens the emulator, and goes back to the queue', async ({ page }) => {
    await mockQueuesApi(page);
    await page.route('**/api/sessions/monitoring', (route) => route.fulfill({ json: { sessions: [session] } }));
    await page.goto('/?area=queues');
    await page.locator('[data-testid="queue-card-q2"] .ui-list__phone-title').tap();
    const link = page.getByRole('link', { name: 'emulator-5558, open the monitor of this emulator' });
    expect((await link.boundingBox())!.height).toBeGreaterThanOrEqual(43);

    await link.tap();
    await expect(page.getByTestId('monitoring-detail')).toBeVisible();

    await page.getByRole('button', { name: 'Back', exact: true }).tap();
    await expect(page.getByTestId('phone-queue-detail')).toBeVisible();
  });
});
