import { expect, test, type Locator, type Page } from '@playwright/test';
import { mockAccountBackupsApi } from './helpers/accountBackupsMock';
import { mockAuthoringApi } from './helpers/authoringMock';
import { mockEmulatorsApi } from './helpers/emulatorsMock';
import { mockGameInstallApi } from './helpers/gameInstallMock';
import { mockMonitoringApi } from './helpers/monitoringMock';
import { mockNotificationsApi } from './helpers/notificationsMock';
import { watchPageErrors } from './helpers/pageErrors';
import { mockQueuesApi } from './helpers/queuesMock';
import { mockSettingsApi } from './helpers/settingsMock';

/**
 * Feature 239: each navigation control opens the main view of its target (SC-002). Each test opens an item where the
 * page has one, goes to a different tab, and comes back. It also does a reload after a tab click. All API routes are
 * mocked.
 */
const topTab = (page: Page, name: string) => page.getByRole('navigation', { name: 'Primary Navigation' }).getByRole('tab', { name, exact: true });
const authoringTab = (page: Page, name: string) => page.getByRole('navigation', { name: 'Authoring Navigation' }).getByRole('tab', { name, exact: true });
const settingsTab = (page: Page, name: string) => page.getByRole('navigation', { name: 'Settings Navigation' }).getByRole('tab', { name, exact: true });

test.beforeEach(async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 800 });
});

test.describe('Main tabs open their main view (desktop)', () => {
  test('Queues: the detail does not stay after a visit to another tab, also after a reload', async ({ page }) => {
    const errors = watchPageErrors(page);
    await mockQueuesApi(page);
    await page.goto('/?area=queues');
    await page.getByRole('button', { name: 'PNS Daily', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'PNS Daily', level: 2 })).toBeVisible();

    await topTab(page, 'Authoring').click();
    await topTab(page, 'Queues').click();
    await expect(page.locator('table.queues-table')).toBeVisible();

    await page.getByRole('button', { name: 'PNS Daily', exact: true }).click();
    await expect(page.getByRole('heading', { name: 'PNS Daily', level: 2 })).toBeVisible();
    await topTab(page, 'Queues').click();
    await expect(page.locator('table.queues-table')).toBeVisible();
    await page.reload();
    await expect(page.locator('table.queues-table')).toBeVisible();
    await errors.expectNone();
  });

  test('Monitor: the detail does not stay, and the address has no session, also after a reload', async ({ page }) => {
    const errors = watchPageErrors(page);
    await mockMonitoringApi(page);
    await page.goto('/?area=monitoring');
    await page.getByTestId('session-row-a').click();
    await expect(page.getByTestId('monitoring-detail')).toBeVisible();

    await topTab(page, 'Queues').click();
    await topTab(page, 'Monitor').click();
    await expect(page.locator('table.session-list')).toBeVisible();

    await page.getByTestId('session-row-a').click();
    await expect(page.getByTestId('monitoring-detail')).toBeVisible();
    await topTab(page, 'Monitor').click();
    await expect(page.locator('table.session-list')).toBeVisible();
    expect(page.url()).not.toContain('session=');
    await page.reload();
    await expect(page.locator('table.session-list')).toBeVisible();
    await expect(page.getByTestId('monitoring-detail')).toHaveCount(0);
    await errors.expectNone();
  });

  test('Alerts: the page shows after a visit to another tab and after a reload', async ({ page }) => {
    const errors = watchPageErrors(page);
    await mockNotificationsApi(page);
    await page.goto('/?area=queues');
    for (let i = 0; i < 2; i += 1) {
      await topTab(page, 'Alerts').click();
      await expect(page.getByRole('heading', { name: 'Alerts', level: 2 })).toBeVisible();
      await topTab(page, 'Queues').click();
    }
    await topTab(page, 'Alerts').click();
    await page.reload();
    await expect(page.getByRole('heading', { name: 'Alerts', level: 2 })).toBeVisible();
    await errors.expectNone();
  });

  test('Settings: the first page is Emulators, also when a different entry was open', async ({ page }) => {
    const errors = watchPageErrors(page);
    await mockEmulatorsApi(page);
    await page.goto('/?area=update');
    await expect(settingsTab(page, 'Update')).toHaveAttribute('aria-selected', 'true');
    await topTab(page, 'Settings').click();
    await expect(settingsTab(page, 'Emulators')).toHaveAttribute('aria-selected', 'true');
    await expect(page.getByText('1 of 2 emulators use the recommended settings.')).toBeVisible();
    await errors.expectNone();
  });
});

type PageCase = {
  /** The sub-tab or the Settings entry. */
  name: string;
  mock: (page: Page) => Promise<unknown>;
  /** Open an item of the page. Left out for a page with no item. */
  openItem?: (page: Page) => Promise<void>;
  /** Shows only while the item is open. */
  item?: (page: Page) => Locator;
  /** Shows on the main view of the page. */
  main: (page: Page) => Locator;
};

const authoringCases: PageCase[] = [
  {
    name: 'Sequences',
    mock: mockAuthoringApi,
    openItem: (page) => page.getByTestId('sequence-row-s1').click(),
    item: (page) => page.getByRole('heading', { name: 'Daily farm' }),
    main: (page) => page.getByTestId('sequence-row-s1'),
  },
  {
    name: 'Commands',
    mock: mockAuthoringApi,
    openItem: (page) => page.getByTestId('command-row-c1').click(),
    item: (page) => page.getByRole('heading', { name: 'Open shop' }),
    main: (page) => page.getByTestId('command-row-c1'),
  },
  {
    name: 'Games',
    mock: mockAuthoringApi,
    openItem: (page) => page.getByTestId('game-row-g1').click(),
    item: (page) => page.getByRole('heading', { name: 'Alpha Game' }),
    main: (page) => page.getByTestId('game-row-g1'),
  },
  {
    name: 'Images',
    mock: async (page) => { (await mockAuthoringApi(page)).imageIds = ['gold-coin']; },
    openItem: (page) => page.getByTestId('image-row-gold-coin').click(),
    item: (page) => page.getByTestId('selected-image-id'),
    main: (page) => page.getByTestId('image-row-gold-coin'),
  },
  {
    // This page has no item. Its Restore mode must not stay.
    name: 'Backup & Restore',
    mock: mockAuthoringApi,
    openItem: (page) => page.getByRole('radio', { name: 'Restore' }).click(),
    item: (page) => page.getByRole('radio', { name: 'Restore', checked: true }),
    main: (page) => page.getByRole('radio', { name: 'Backup', checked: true }),
  },
];

const settingsCases: PageCase[] = [
  {
    name: 'Emulators',
    mock: mockEmulatorsApi,
    openItem: (page) => page.getByRole('button', { name: 'Settings of Monday' }).click(),
    item: (page) => page.getByLabel('Memory (MB)'),
    main: (page) => page.getByText('1 of 2 emulators use the recommended settings.'),
  },
  {
    name: 'Game install',
    mock: (page) => mockGameInstallApi(page),
    openItem: (page) => page.locator('details.game-install-advanced summary').click(),
    item: (page) => page.locator('details.game-install-advanced[open]'),
    main: (page) => page.getByRole('region', { name: 'Install the game' }),
  },
  { name: 'Account backups', mock: mockAccountBackupsApi, main: (page) => page.getByRole('region', { name: 'Back up an account' }) },
  { name: 'Gamepacks', mock: mockSettingsApi, main: (page) => page.getByRole('button', { name: 'Update alpha 1.2.0' }) },
  {
    // The Verbose tab must not stay.
    name: 'Execution logs',
    mock: mockSettingsApi,
    openItem: (page) => page.getByRole('tab', { name: 'Verbose' }).click(),
    item: (page) => page.locator('tr.execution-logs-row').first(),
    main: (page) => page.getByRole('tab', { name: 'Standard', selected: true }),
  },
  {
    name: 'Alert settings',
    mock: mockNotificationsApi,
    openItem: (page) => page.getByRole('button', { name: 'Add target' }).click(),
    item: (page) => page.getByTestId('target-editor'),
    main: (page) => page.getByTestId('target-row-t2'),
  },
  { name: 'Execution', mock: mockSettingsApi, main: (page) => page.getByRole('heading', { name: 'Execution', exact: true }) },
  {
    name: 'Configuration',
    mock: mockSettingsApi,
    openItem: (page) => page.getByRole('button', { name: 'Edit GAMEBOT_TESSERACT_LANG' }).click(),
    item: (page) => page.getByRole('dialog', { name: 'Edit GAMEBOT_TESSERACT_LANG' }),
    main: (page) => page.getByRole('heading', { name: 'Parameters' }),
  },
  { name: 'Update', mock: mockSettingsApi, main: (page) => page.getByRole('heading', { name: 'Update', exact: true }) },
];

/** Run the 4 checks of one page: a visit to another main tab, a click on the open page, a visit to a neighbor, a reload. */
const checkPage = async (page: Page, c: PageCase, mainTab: string, tab: (page: Page, name: string) => Locator, neighbor: string) => {
  const errors = watchPageErrors(page);
  const open = async () => {
    if (!c.openItem || !c.item) return;
    await c.openItem(page);
    await expect(c.item(page)).toBeVisible();
  };
  const expectMain = async () => {
    await expect(tab(page, c.name)).toHaveAttribute('aria-selected', 'true');
    await expect(c.main(page)).toBeVisible();
    if (c.item) await expect(c.item(page)).toHaveCount(0);
  };

  await c.mock(page);
  await page.goto('/?area=queues');
  await topTab(page, mainTab).click();
  await tab(page, c.name).click();
  await expectMain();

  await open();
  await topTab(page, 'Queues').click();
  await topTab(page, mainTab).click();
  await tab(page, c.name).click();
  await expectMain();

  await open();
  await tab(page, neighbor).click();
  await expect(tab(page, neighbor)).toHaveAttribute('aria-selected', 'true');
  await tab(page, c.name).click();
  await expectMain();

  await open();
  await tab(page, c.name).click();
  await expectMain();

  await page.reload();
  await expectMain();
  await errors.expectNone();
};

test.describe('Authoring sub-tabs open their main view (desktop)', () => {
  for (const c of authoringCases) {
    test(`${c.name}: no item stays`, async ({ page }) => {
      await checkPage(page, c, 'Authoring', authoringTab, c.name === 'Games' ? 'Commands' : 'Games');
    });
  }

  test('the Authoring tab opens the Sequences list from an open command', async ({ page }) => {
    const errors = watchPageErrors(page);
    await mockAuthoringApi(page);
    await page.goto('/?tab=Commands');
    await page.getByTestId('command-row-c1').click();
    await expect(page.getByRole('heading', { name: 'Open shop' })).toBeVisible();
    await topTab(page, 'Authoring').click();
    await expect(authoringTab(page, 'Sequences')).toHaveAttribute('aria-selected', 'true');
    await expect(page.getByTestId('sequence-row-s1')).toBeVisible();
    await errors.expectNone();
  });

  test('an old item link does not open the item again after a tab click and a reload', async ({ page }) => {
    const errors = watchPageErrors(page);
    await mockAuthoringApi(page);
    await page.goto('/commands/c1/edit');
    await expect(page.getByRole('heading', { name: 'Open shop' })).toBeVisible();
    await authoringTab(page, 'Commands').click();
    await expect(page.getByTestId('command-row-c1')).toBeVisible();
    await page.reload();
    await expect(page.getByTestId('command-row-c1')).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Open shop' })).toHaveCount(0);
    await errors.expectNone();
  });

  test('a tab click leaves the Not Found page of an old address', async ({ page }) => {
    const errors = watchPageErrors(page);
    await mockQueuesApi(page);
    await page.goto('/triggers');
    await expect(page.getByRole('heading', { name: 'Not Found' })).toBeVisible();
    await topTab(page, 'Queues').click();
    await expect(page.locator('table.queues-table')).toBeVisible();
    await page.reload();
    await expect(page.locator('table.queues-table')).toBeVisible();
    await errors.expectNone();
  });
});

test.describe('Settings entries open their main view (desktop)', () => {
  // The neighbor must work with the mock of the case, so it is a page that needs no list of its own.
  for (const c of settingsCases) {
    test(`${c.name}: no item stays`, async ({ page }) => {
      await checkPage(page, c, 'Settings', settingsTab, c.name === 'Execution' ? 'Update' : 'Execution');
    });
  }
});
