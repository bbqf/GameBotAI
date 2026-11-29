import { expect, test } from '@playwright/test';
import { mockQueuesApi } from './helpers/queuesMock';

/**
 * Feature 210 (contract P-01 to P-04): the phone queue detail and entry page. They run against the built UI at 360 x 640.
 * A jsdom test cannot measure layout. All API routes are mocked.
 */
const openQueue = async (page: import('@playwright/test').Page, name = 'PNS Daily') => {
  await mockQueuesApi(page);
  await page.goto('/?area=queues');
  await page.getByRole('button', { name: `Open ${name}` }).click();
  await expect(page.getByTestId('phone-queue-detail')).toBeVisible();
};

test.describe('Queue detail on the phone', () => {
  test('P-01: the app bar shows Back and the queue name, and there is no text back button', async ({ page }) => {
    await openQueue(page);

    await expect(page.getByRole('heading', { name: 'PNS Daily', level: 1 })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Back', exact: true })).toBeVisible();
    await expect(page.getByText('← Back')).toHaveCount(0);
  });

  test('P-02: the chip line, the Sequences card with group titles, 64 px rows, and the footer Start', async ({ page }) => {
    await openQueue(page);

    await expect(page.getByTestId('queue-status')).toBeVisible();
    const sequences = page.getByRole('region', { name: 'Sequences' });
    await expect(sequences.getByText('Once per run', { exact: true })).toBeVisible();
    await expect(sequences.getByText('Scheduled', { exact: true })).toBeVisible();
    const rows = sequences.locator('.phone-schedule-row');
    const count = await rows.count();
    expect(count).toBe(4);
    for (let i = 0; i < count; i += 1) {
      const box = (await rows.nth(i).boundingBox())!;
      expect(Math.abs(box.height - 64)).toBeLessThanOrEqual(1);
    }
    const start = (await page.getByRole('button', { name: 'Start', exact: true }).boundingBox())!;
    expect(start.height).toBeGreaterThanOrEqual(44);
  });

  test('P-03: a tap on a row opens the entry page with the entry name, the Schedule card, and Cancel and Save', async ({ page }) => {
    await openQueue(page);

    await page.getByRole('button', { name: 'Entry settings for Collect rewards' }).click();

    await expect(page.getByTestId('phone-entry-page')).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Collect rewards', level: 1 })).toBeVisible();
    await expect(page.getByRole('region', { name: 'Schedule' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Cancel', exact: true })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Save', exact: true })).toBeVisible();
  });

  for (const width of [320, 360, 390]) {
    test(`P-04: no sideways scroll at ${width} px on the detail page and the entry page`, async ({ page }) => {
      await page.setViewportSize({ width, height: 640 });
      await openQueue(page);
      const overflows = () => page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth);
      expect(await overflows()).toBe(false);

      await page.getByRole('button', { name: 'Entry settings for Collect rewards' }).click();
      await expect(page.getByTestId('phone-entry-page')).toBeVisible();
      expect(await overflows()).toBe(false);
    });
  }
});
