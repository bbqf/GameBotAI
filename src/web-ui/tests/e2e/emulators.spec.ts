import { expect, test } from '@playwright/test';
import { mockEmulatorsApi } from './helpers/emulatorsMock';

/**
 * Feature 234: the Emulators page on the desktop, against the built UI with a mocked API. The phone layout is in
 * emulators.mobile.spec.ts.
 */
test.describe('Emulators on the desktop', () => {
  test('Settings opens the Emulators page with the list and the groups', async ({ page }) => {
    await mockEmulatorsApi(page);
    await page.goto('/?area=authoring');
    await page.getByRole('tab', { name: 'Settings', exact: true }).click();

    const nav = page.getByRole('navigation', { name: 'Settings Navigation' });
    await expect(nav.getByText('Emulators and games')).toBeVisible();
    await expect(nav.getByRole('tab', { name: 'Emulators' })).toHaveAttribute('aria-selected', 'true');
    await expect(page.getByText('Monday')).toBeVisible();
    await expect(page.getByText('Exo')).toBeVisible();
    await expect(page.getByText('1 of 2 emulators use the recommended settings.')).toBeVisible();
    await expect(page.getByText('memory: 2048, use 4096')).toBeVisible();
  });

  test('a settings change of a stopped emulator sends only the changed value', async ({ page }) => {
    const state = await mockEmulatorsApi(page);
    await page.goto('/?area=emulators');

    await page.getByRole('button', { name: 'Settings of Monday' }).click();
    await page.getByLabel('Memory (MB)').selectOption('2048');
    await page.getByRole('button', { name: 'Save', exact: true }).click();

    await expect(page.getByText('The settings of Monday are saved.')).toBeVisible();
    expect(state.bodies.find((b) => (b as { settings?: unknown }).settings)).toMatchObject({ settings: { memoryMb: 2048 }, confirmRestart: false });
  });

  test('a running emulator asks for a restart first', async ({ page }) => {
    const state = await mockEmulatorsApi(page);
    await page.goto('/?area=emulators');

    await page.getByRole('button', { name: 'Settings of Exo' }).click();
    await page.getByLabel('Memory (MB)').selectOption('4096');
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: 'Restart the emulator?' });
    await expect(dialog).toBeVisible();
    expect(state.calls.filter((c) => c.startsWith('PUT') && c.includes('/settings'))).toHaveLength(0);
    await dialog.getByRole('button', { name: 'Restart and save' }).click();

    await expect(page.getByText('The settings of Exo are saved.')).toBeVisible();
    expect(state.bodies.find((b) => (b as { settings?: unknown }).settings)).toMatchObject({ confirmRestart: true });
  });

  test('the create form checks the name and sends the request', async ({ page }) => {
    const state = await mockEmulatorsApi(page);
    await page.goto('/?area=emulators');

    await page.getByRole('button', { name: 'Create emulator' }).click();
    await page.getByLabel('Name').fill('Mon/day');
    await expect(page.getByText('Do not use these characters: /')).toBeVisible();
    await page.getByLabel('Name').fill('Farm-3');
    await page.getByRole('button', { name: 'Create', exact: true }).click();

    await expect(page.getByText('The new emulator Farm-3 is in the line.')).toBeVisible();
    expect(state.bodies.find((b) => (b as { name?: string }).name === 'Farm-3')).toMatchObject({ applyRecommended: true });
  });

  test('delete asks first and says that the account is backed up', async ({ page }) => {
    const state = await mockEmulatorsApi(page);
    await page.goto('/?area=emulators');

    await page.getByRole('button', { name: 'Delete Monday' }).click();
    const dialog = page.getByRole('dialog', { name: 'Delete Monday?' });
    await expect(dialog.getByText(/backs up the game account first/)).toBeVisible();
    await dialog.getByRole('button', { name: 'Delete', exact: true }).click();

    await expect(page.getByText('Monday is in the line for delete.')).toBeVisible();
    expect(state.calls.some((c) => c.startsWith('DELETE /api/emulators/ldplayer%3a0') || c.startsWith('DELETE /api/emulators/ldplayer:0'))).toBe(true);
  });

  test('Apply recommended to all lists the emulators that differ', async ({ page }) => {
    const state = await mockEmulatorsApi(page);
    await page.goto('/?area=emulators');

    await page.getByRole('button', { name: 'Apply recommended to all' }).click();
    const dialog = page.getByRole('dialog', { name: 'Apply the recommended settings' });
    await expect(dialog.getByText('Exo (running, restarts)')).toBeVisible();
    await dialog.getByRole('button', { name: 'Apply', exact: true }).click();

    await expect(page.getByText('1 emulator is in the line.')).toBeVisible();
    expect(state.bodies.find((b) => (b as { keys?: unknown }).keys)).toMatchObject({ keys: ['ldplayer:1'], confirmRestart: true });
  });
});
