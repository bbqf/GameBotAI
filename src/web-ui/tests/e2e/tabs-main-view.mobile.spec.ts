import { expect, test, type Locator, type Page } from '@playwright/test';
import { mockAccountBackupsApi } from './helpers/accountBackupsMock';
import { mockEmulatorsApi } from './helpers/emulatorsMock';
import { mockGameInstallApi } from './helpers/gameInstallMock';
import { mockMonitoringApi } from './helpers/monitoringMock';
import { mockNotificationsApi } from './helpers/notificationsMock';
import { watchPageErrors } from './helpers/pageErrors';
import { mockQueuesApi } from './helpers/queuesMock';
import { mockSettingsApi } from './helpers/settingsMock';

/**
 * Feature 239: the phone tab bar opens the main view, browser back opens the page that the operator left, and the back
 * control of a More page opens More. All API routes are mocked.
 */
const bar = (page: Page, name: string) => page.getByRole('navigation', { name: 'Primary Navigation' }).getByRole('button', { name, exact: true });
const headerBack = (page: Page) => page.locator('.phone-header').getByRole('button', { name: 'Back', exact: true });

test.describe('Tabs open their main view (phone)', () => {
  test('Monitor: a tab shows the list, and back shows the detail again', async ({ page }) => {
    const errors = watchPageErrors(page);
    await mockMonitoringApi(page);
    await page.goto('/?area=monitoring');
    await page.getByRole('button', { name: 'Open Device A' }).tap();
    await expect(page.getByTestId('monitoring-detail')).toBeVisible();

    await bar(page, 'Monitor').tap();
    await expect(page.getByTestId('session-row-a')).toBeVisible();
    await expect(page.getByTestId('monitoring-detail')).toHaveCount(0);

    await page.goBack();
    await expect(page.getByTestId('monitoring-detail')).toBeVisible();
    await page.getByRole('button', { name: 'Back', exact: true }).tap();
    await expect(page.getByTestId('session-row-a')).toBeVisible();

    await page.getByRole('button', { name: 'Open Device A' }).tap();
    await expect(page.getByTestId('monitoring-detail')).toBeVisible();
    await bar(page, 'Queues').tap();
    await bar(page, 'Monitor').tap();
    await expect(page.getByTestId('session-row-a')).toBeVisible();
    await page.reload();
    await expect(page.getByTestId('session-row-a')).toBeVisible();
    await expect(page.getByTestId('monitoring-detail')).toHaveCount(0);
    await errors.expectNone();
  });

  test('Queues: a tab shows the list, and back shows the detail again', async ({ page }) => {
    const errors = watchPageErrors(page);
    await mockQueuesApi(page);
    await page.goto('/?area=queues');
    const card = page.locator('[data-testid="queue-card-q2"] .ui-list__phone-title');
    await card.tap();
    await expect(page.getByTestId('phone-queue-detail')).toBeVisible();

    await bar(page, 'Queues').tap();
    await expect(card).toBeVisible();
    await expect(page.getByTestId('phone-queue-detail')).toHaveCount(0);

    await page.goBack();
    await expect(page.getByTestId('phone-queue-detail')).toBeVisible();
    await headerBack(page).tap();
    await expect(card).toBeVisible();

    await card.tap();
    await expect(page.getByTestId('phone-queue-detail')).toBeVisible();
    await bar(page, 'More').tap();
    await bar(page, 'Queues').tap();
    await expect(card).toBeVisible();
    await page.reload();
    await expect(card).toBeVisible();
    await expect(page.getByTestId('phone-queue-detail')).toHaveCount(0);
    await errors.expectNone();
  });

  test('Alerts: the page shows after a visit to another tab and after a reload', async ({ page }) => {
    const errors = watchPageErrors(page);
    await mockNotificationsApi(page);
    await page.goto('/?area=queues');
    await bar(page, 'Alerts').tap();
    await expect(page.locator('.phone-header__title')).toHaveText('Alerts');
    await bar(page, 'More').tap();
    await bar(page, 'Alerts').tap();
    await expect(page.locator('.phone-header__title')).toHaveText('Alerts');
    await page.reload();
    await expect(page.locator('.phone-header__title')).toHaveText('Alerts');
    await errors.expectNone();
  });
});

type MoreCase = {
  name: string;
  mock: (page: Page) => Promise<unknown>;
  openItem?: (page: Page) => Promise<void>;
  item?: (page: Page) => Locator;
  /** The item is a full page that covers the tab bar. The operator leaves it with browser back. */
  fullPage?: boolean;
};

const moreCases: MoreCase[] = [
  {
    name: 'Emulators',
    mock: mockEmulatorsApi,
    openItem: (page) => page.getByRole('button', { name: 'Settings of Monday' }).tap(),
    item: (page) => page.getByLabel('Memory (MB)'),
    fullPage: true,
  },
  {
    name: 'Game install',
    mock: (page) => mockGameInstallApi(page),
    openItem: (page) => page.locator('details.game-install-advanced summary').tap(),
    item: (page) => page.locator('details.game-install-advanced[open]'),
  },
  { name: 'Account backups', mock: mockAccountBackupsApi },
  { name: 'Gamepacks', mock: mockSettingsApi },
  { name: 'Execution logs', mock: mockSettingsApi },
  {
    name: 'Alert settings',
    mock: mockNotificationsApi,
    openItem: (page) => page.getByRole('button', { name: 'Add target' }).tap(),
    item: (page) => page.getByTestId('target-editor'),
    fullPage: true,
  },
  {
    name: 'Configuration',
    mock: mockSettingsApi,
    openItem: (page) => page.getByRole('button', { name: 'Edit GAMEBOT_TESSERACT_LANG' }).tap(),
    item: (page) => page.getByRole('dialog', { name: 'Edit GAMEBOT_TESSERACT_LANG' }),
    fullPage: true,
  },
  { name: 'Update', mock: mockSettingsApi },
];

test.describe('The More pages open their main view (phone)', () => {
  for (const c of moreCases) {
    test(`${c.name}: no item stays, and the back control opens More`, async ({ page }) => {
      const errors = watchPageErrors(page);
      const title = page.locator('.phone-header__title');
      const row = page.locator('button.phone-more__row').filter({ hasText: c.name });
      const expectMain = async () => {
        await expect(title).toHaveText(c.name);
        if (c.item) await expect(c.item(page)).toHaveCount(0);
      };

      await c.mock(page);
      await page.goto('/?area=more');
      await row.tap();
      await expectMain();

      if (c.openItem && c.item) {
        await c.openItem(page);
        await expect(c.item(page)).toBeVisible();
      }
      if (c.fullPage) await page.goBack();
      else await bar(page, 'More').tap();
      await expect(title).toHaveText('More');
      await row.tap();
      await expectMain();
      await page.reload();
      await expectMain();

      await headerBack(page).tap();
      await expect(title).toHaveText('More');
      await errors.expectNone();
    });
  }
});
