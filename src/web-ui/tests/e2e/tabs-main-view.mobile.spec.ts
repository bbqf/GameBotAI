import { expect, test } from '@playwright/test';
import { mockMonitoringApi } from './helpers/monitoringMock';

/**
 * Feature 239: the phone tab bar opens the main view, and browser back opens the page that the operator left.
 */
test.describe('Tabs open their main view (phone)', () => {
  test('a tab shows the list, and back shows the detail again', async ({ page }) => {
    await mockMonitoringApi(page);
    await page.goto('/?area=monitoring');
    await page.getByRole('button', { name: 'Open Device A' }).tap();
    await expect(page.getByTestId('monitoring-detail')).toBeVisible();

    await page.getByRole('button', { name: 'Monitor', exact: true }).tap();
    await expect(page.getByTestId('session-row-a')).toBeVisible();
    await expect(page.getByTestId('monitoring-detail')).toHaveCount(0);

    await page.goBack();
    await expect(page.getByTestId('monitoring-detail')).toBeVisible();
    await page.getByRole('button', { name: 'Back', exact: true }).tap();
    await expect(page.getByTestId('session-row-a')).toBeVisible();
  });
});
