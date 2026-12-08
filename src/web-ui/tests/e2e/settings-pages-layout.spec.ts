import { expect, test } from '@playwright/test';
import type { Page } from '@playwright/test';
import { mockSettingsApi } from './helpers/settingsMock';

/**
 * Feature 212 (contract S1 to S6): the five Settings pages on a 1280 px desktop. A jsdom test cannot measure layout.
 * All API routes are mocked.
 */
const TOLERANCE = 1;

const height = async (locator: ReturnType<Page['locator']>) => (await locator.boundingBox())!.height;

const noPageOverflow = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth);

const noOldControls = async (page: Page) => {
  await expect(page.locator('[class^="btn"], [class*=" btn"]')).toHaveCount(0);
  const text = await page.locator('main').innerText();
  for (const glyph of ['▸', '▾', '⠿']) expect(text).not.toContain(glyph);
};

test.describe('Settings pages on the desktop', () => {
  test('S1/S2: Execution logs has one header, a filter bar on one row, 56 px runs, and 48 px steps', async ({ page }) => {
    await mockSettingsApi(page);
    await page.goto('/?area=execution-logs');
    // Feature 228: the page opens on the Standard tab. The rows of this test are in the Verbose tab.
    await page.getByRole('tab', { name: 'Verbose' }).click();

    await expect(page.locator('.ui-page-header')).toHaveCount(1);
    await expect(page.getByRole('heading', { name: 'Execution logs', level: 2 })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Refresh' })).toBeVisible();
    // The white card around the page is gone.
    const background = await page.locator('main.content').evaluate((el) => getComputedStyle(el).backgroundImage);
    expect(background).toBe('none');

    const bar = page.locator('.ui-filter-bar');
    const tops: number[] = [];
    for (const name of ['Filter by name', 'Status', 'Origin', 'Filter by time', 'Time']) {
      const control = bar.getByLabel(name, { exact: true });
      await expect(control).toBeVisible();
      tops.push((await control.boundingBox())!.y);
    }
    expect(Math.max(...tops) - Math.min(...tops)).toBeLessThanOrEqual(4);

    const rows = page.locator('tr.execution-logs-row[data-depth="0"]');
    await expect(rows).toHaveCount(14);
    expect(Math.abs((await height(rows.first())) - 56)).toBeLessThanOrEqual(TOLERANCE);
    await expect(page.locator('.ui-chip').filter({ hasText: 'Failed' }).first()).toBeVisible();
    await expect(page.locator('.ui-chip').filter({ hasText: 'Running' }).first()).toBeVisible();

    // A run with no steps has no expand button.
    await expect(page.getByText('Done run 1', { exact: true }).locator('xpath=ancestor::tr').getByRole('button')).toHaveCount(0);

    const failed = page.getByText('Failed run', { exact: true }).locator('xpath=ancestor::tr');
    const expand = failed.getByRole('button', { name: 'Expand sub-elements' });
    await expect(expand).toHaveAttribute('aria-expanded', 'false');
    await expand.click();
    const steps = page.locator('tr.execution-logs-row[data-depth="1"]');
    await expect(steps).toHaveCount(2);
    expect(Math.abs((await height(steps.first())) - 48)).toBeLessThanOrEqual(TOLERANCE);
    // The name cell of a step is indented 24 px more than the name cell of a run.
    const runPad = await failed.locator('.execution-logs-cell-name').evaluate((el) => parseFloat(getComputedStyle(el).paddingLeft));
    const stepPad = await steps.first().locator('.execution-logs-cell-name').evaluate((el) => parseFloat(getComputedStyle(el).paddingLeft));
    expect(Math.abs(stepPad - runPad - 24)).toBeLessThanOrEqual(TOLERANCE);
    // A failed result has the danger color.
    const resultColor = await failed.locator('.execution-logs-cell-info').evaluate((el) => getComputedStyle(el).color);
    const normalColor = await page.locator('tr.execution-logs-row[data-depth="0"]').last().locator('.execution-logs-cell-info').evaluate((el) => getComputedStyle(el).color);
    expect(resultColor).not.toBe(normalColor);

    await noOldControls(page);
  });

  test('S2: the Status select filters the list', async ({ page }) => {
    const state = await mockSettingsApi(page);
    await page.goto('/?area=execution-logs');
    await page.getByRole('tab', { name: 'Verbose' }).click();
    await expect(page.locator('tr.execution-logs-row')).toHaveCount(14);

    await page.getByLabel('Status', { exact: true }).selectOption('failure');

    await expect(page.locator('tr.execution-logs-row')).toHaveCount(1);
    expect(state.calls.some((c) => c.includes('filterStatus=failure'))).toBe(true);
  });

  test('S3: Configuration has cards, 56 px rows, and a one-key edit panel', async ({ page }) => {
    const state = await mockSettingsApi(page);
    await page.goto('/?area=configuration');

    await expect(page.locator('.ui-page-header')).toHaveCount(1);
    for (const name of ['Connection', 'Parameters', 'Policy files']) {
      await expect(page.getByRole('heading', { name, level: 3 })).toBeVisible();
    }
    await expect(page.getByLabel('Service address')).toBeVisible();
    await expect(page.getByLabel('Access token')).toBeVisible();
    await expect(page.getByRole('switch', { name: 'Remember the token' })).toBeVisible();
    await expect(page.getByText('Apply All')).toHaveCount(0);

    const rows = page.locator('.config-param-row');
    await expect(rows).toHaveCount(7);
    expect(Math.abs((await height(rows.first())) - 56)).toBeLessThanOrEqual(TOLERANCE);
    await expect(page.getByRole('button', { name: 'Edit GAMEBOT_PORT' })).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Edit GAMEBOT_ADB_PATH' })).toHaveCount(0);
    await expect(page.getByRole('img', { name: 'Read-only' })).toHaveCount(3);
    await expect(page.getByText('••••')).toBeVisible();

    await page.getByRole('button', { name: 'Edit GAMEBOT_TESSERACT_LANG' }).click();
    const panel = page.getByRole('dialog', { name: 'Edit GAMEBOT_TESSERACT_LANG' });
    await expect(panel).toBeVisible();
    expect(Math.abs((await panel.boundingBox())!.width - 480)).toBeLessThanOrEqual(TOLERANCE);
    await expect(panel.getByLabel('Value', { exact: true })).toBeVisible();
    await expect(panel.getByRole('switch', { name: 'Use the default value' })).toBeVisible();
    const buttons = panel.getByRole('button');
    await expect(buttons.last()).toHaveText('Apply');
    await panel.getByLabel('Value', { exact: true }).fill('deu');
    await panel.getByRole('button', { name: 'Apply' }).click();

    await expect(panel).toHaveCount(0);
    expect(state.updates).toHaveLength(1);
    expect(state.updates[0].body).toEqual({ updates: { GAMEBOT_TESSERACT_LANG: 'deu' } });

    // A policy file opens in place.
    const policy = page.getByRole('button', { name: /Execution log policy/ });
    await expect(policy).toHaveAttribute('aria-expanded', 'false');
    expect(Math.abs((await height(policy)) - 56)).toBeLessThanOrEqual(TOLERANCE);
    await policy.click();
    await expect(policy).toHaveAttribute('aria-expanded', 'true');
    await expect(page.getByText('MaxEntries')).toBeVisible();
    await expect(page.getByRole('button', { name: /Logging policy/ })).toHaveAttribute('aria-expanded', 'false');

    await noOldControls(page);
  });

  test('S4: Gamepacks has 56 px rows with one main action and a row menu', async ({ page }) => {
    await mockSettingsApi(page);
    await page.goto('/?area=gamepacks');

    await expect(page.locator('.ui-page-header')).toHaveCount(1);
    await expect(page.getByRole('button', { name: 'Refresh' })).toBeVisible();
    const rows = page.locator('.ui-list__row');
    await expect(rows).toHaveCount(3);
    expect(Math.abs((await height(rows.first())) - 56)).toBeLessThanOrEqual(TOLERANCE);

    const alpha = page.locator('.ui-list__row').filter({ hasText: 'alpha' });
    await expect(alpha.locator('.ui-chip')).toHaveText('Update');
    await expect(alpha.getByRole('button', { name: 'Update alpha 1.2.0' })).toHaveClass(/ui-button--primary/);
    const beta = page.locator('.ui-list__row').filter({ hasText: 'beta' });
    await expect(beta.getByRole('button', { name: 'Install beta 0.1.0' })).toHaveClass(/ui-button--secondary/);
    const gamma = page.locator('.ui-list__row').filter({ hasText: 'gamma' });
    await expect(gamma.getByRole('button', { name: /^(Update|Install) gamma/ })).toHaveCount(0);

    await alpha.getByRole('button', { name: 'More actions for alpha' }).click();
    await expect(page.getByRole('menuitem', { name: 'Show changes' })).toBeVisible();

    await expect(page.getByRole('switch', { name: 'Dry run' })).toBeVisible();
    await expect(page.getByRole('switch', { name: 'Take over objects with the same name' })).toBeVisible();
    await expect(page.getByLabel('Catalog location')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Clear token' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Save catalog' })).toBeVisible();

    await noOldControls(page);
  });

  test('S5: Update has the key-value card, header actions, the notes list, and the confirm dialog', async ({ page }) => {
    await mockSettingsApi(page);
    await page.goto('/?area=update');

    await expect(page.locator('.ui-page-header')).toHaveCount(1);
    const actions = page.locator('.ui-page-header__actions').getByRole('button');
    await expect(actions.first()).toHaveText('Check for updates');
    await expect(actions.last()).toHaveText('Install 1.13.0');
    const kv = page.locator('.ui-kv');
    for (const label of ['Installed version', 'Latest version', 'Status', 'Last check']) {
      await expect(kv).toContainText(label);
    }
    await expect(kv.locator('.ui-chip')).toHaveText('Update available');
    const notes = page.getByRole('region', { name: 'Release notes' });
    await expect(notes.getByRole('heading', { name: 'What is new in 1.13.0' })).toBeVisible();
    await expect(notes.getByRole('listitem')).toHaveCount(2);
    const family = await notes.locator('p').first().evaluate((el) => getComputedStyle(el).fontFamily);
    expect(family.toLowerCase()).not.toContain('mono');

    await page.getByRole('button', { name: 'Install 1.13.0' }).click();
    const dialog = page.getByRole('dialog', { name: 'Install update 1.13.0?' });
    await expect(dialog).toBeVisible();
    await expect(dialog.getByRole('button', { name: 'Cancel' })).toBeVisible();
    await expect(dialog.getByRole('button', { name: 'Stop queues and install' })).toBeVisible();

    await noOldControls(page);
  });

  test('S6: Execution has 2 columns at 1280 px, 1 column under 1100 px, and no SessionId field', async ({ page }) => {
    await mockSettingsApi(page);
    await page.goto('/?area=execution');

    await expect(page.locator('.ui-page-header')).toHaveCount(1);
    for (const name of ['Session', 'Run a command', 'Run a sequence']) {
      await expect(page.getByRole('heading', { name, level: 3 })).toBeVisible();
    }
    await expect(page.getByLabel('Game', { exact: true })).toBeVisible();
    await expect(page.getByLabel('Device', { exact: true })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Start session' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Stop session of Alpha Game' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Run command' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Run sequence' })).toBeVisible();
    await expect(page.getByLabel(/SessionId/i)).toHaveCount(0);
    await expect(page.locator('main')).not.toContainText('sessionId');

    const session = (await page.getByRole('region', { name: 'Session' }).boundingBox())!;
    const command = (await page.getByRole('region', { name: 'Run a command' }).boundingBox())!;
    expect(command.x).toBeGreaterThan(session.x + session.width - 2);

    await page.setViewportSize({ width: 1024, height: 800 });
    const narrowSession = (await page.getByRole('region', { name: 'Session' }).boundingBox())!;
    const narrowCommand = (await page.getByRole('region', { name: 'Run a command' }).boundingBox())!;
    expect(narrowCommand.y).toBeGreaterThan(narrowSession.y + narrowSession.height - 2);

    await noOldControls(page);
  });

  for (const area of ['execution-logs', 'configuration', 'gamepacks', 'update', 'execution']) {
    test(`S1: ${area} has no sideways scroll at 1024 px`, async ({ page }) => {
      await mockSettingsApi(page);
      await page.setViewportSize({ width: 1024, height: 800 });
      await page.goto(`/?area=${area}`);
      await expect(page.locator('.ui-page-header')).toHaveCount(1);
      await page.waitForLoadState('networkidle');
      expect(await noPageOverflow(page)).toBe(false);
    });
  }
});
