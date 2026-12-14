import { expect, test } from '@playwright/test';
import { mockAccountBackupsApi } from './helpers/accountBackupsMock';

/**
 * Feature 231: the Account backups page on the desktop, against the built UI with a mocked API. The phone layout is in
 * account-backups.mobile.spec.ts.
 */
test.describe('Account backups on the desktop', () => {
  test('Settings has the Account backups sub-tab', async ({ page }) => {
    await mockAccountBackupsApi(page);
    await page.goto('/?area=execution-logs');

    await page.getByRole('tab', { name: 'Account backups' }).click();

    expect(page.url()).toContain('account-backups');
    await expect(page.getByRole('region', { name: 'Back up an account' })).toBeVisible();
  });

  test('a backup with root off asks first and sends the confirmation', async ({ page }) => {
    const state = await mockAccountBackupsApi(page);
    await page.goto('/?area=account-backups&gameId=g1');

    await expect(page.getByRole('combobox', { name: 'Game', exact: true })).toHaveValue('g1');
    await page.getByRole('combobox', { name: 'Emulator', exact: true }).selectOption({ label: 'Monday' });
    await page.getByRole('button', { name: 'Back up' }).click();

    await expect(page.getByText('GameBot must restart Monday two times (root access on, then off). Continue?')).toBeVisible();
    expect(state.backups).toHaveLength(0);
    await page.getByRole('button', { name: 'Continue' }).click();

    await expect(page.getByText('Backup made: Alpha Game 2026-12-14 10:00 (Alpha Game, Monday)')).toBeVisible();
    expect(state.backups[0]).toMatchObject({ gameId: 'g1', instanceIndex: 0, confirmations: ['rootRestart'] });
  });

  test('a restore shows the replace warning', async ({ page }) => {
    const state = await mockAccountBackupsApi(page);
    await page.goto('/?area=account-backups');

    await page.getByRole('button', { name: 'Restore Main account' }).click();
    const dialog = page.getByRole('dialog', { name: 'Restore Main account' });
    await dialog.getByRole('combobox', { name: 'Target emulator' }).selectOption({ index: 2 });
    await expect(dialog.getByText(/will be replaced/)).toBeVisible();
    await dialog.getByRole('button', { name: 'Restore', exact: true }).click();

    await expect(page.getByText(/now uses the account Main account/)).toBeVisible();
    expect(state.restores[0]).toMatchObject({ backupId: 'b1', instanceIndex: 1, confirmations: ['replaceAccount'] });
  });
});
