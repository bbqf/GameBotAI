import { expect, test } from '@playwright/test';
import { LONG_FAILURE_DETAILS, mockGameInstallApi } from './helpers/gameInstallMock';

/**
 * Feature 230: the Game install wizard on the desktop, against the built UI with a mocked API. The phone layout is in
 * game-install.mobile.spec.ts.
 */
test.describe('Game install on the desktop', () => {
  test('the Google Play install shows the sign-in step with the live screen', async ({ page }) => {
    const state = await mockGameInstallApi(page);
    await page.goto('/?area=game-install&gameId=g1');

    await expect(page.getByRole('combobox', { name: 'Game' })).toHaveValue('g1');
    await page.getByRole('button', { name: 'Install the game' }).click();

    const signIn = page.getByRole('region', { name: 'Sign in to Google' });
    await expect(signIn).toBeVisible();
    await expect(signIn.getByRole('img', { name: 'Screen of Monday' })).toBeVisible();
    expect(state.starts[0]).toMatchObject({ gameId: 'g1', sourceType: 'googlePlay', instanceIndexes: [0] });
  });

  test('the install without Google shows the risk warning, and Install anyway needs the check box', async ({ page }) => {
    const state = await mockGameInstallApi(page);
    await page.goto('/?area=game-install&gameId=g1');

    await page.getByText('Other ways to install').click();
    await page.getByRole('button', { name: 'Install without Google' }).click();

    const warning = page.getByRole('alertdialog', { name: 'Warning about the game file' });
    await expect(warning).toBeVisible();
    const install = warning.getByRole('button', { name: 'Install anyway' });
    await expect(install).toBeDisabled();
    await warning.getByRole('checkbox', { name: 'I understand the risk' }).check();
    await install.click();

    await expect.poll(() => state.acceptedRisk).toBe(true);
    await expect(page.getByLabel('Risk acceptance')).toBeVisible();
  });

  test('the emulator list has the check box row style', async ({ page }) => {
    await mockGameInstallApi(page);
    await page.goto('/?area=game-install&gameId=g1');

    const row = page.getByTestId('install-emulators').locator('.ui-checklist__row').nth(1);
    await expect(row).toContainText('Monday');
    const style = await row.evaluate((el) => {
      const s = getComputedStyle(el);
      return { display: s.display, height: el.getBoundingClientRect().height };
    });
    expect(style.display).toBe('flex');
    expect(style.height).toBeGreaterThanOrEqual(44);
  });

  test('a failed install shows all of the Android text', async ({ page }) => {
    await mockGameInstallApi(page, { failWithoutGoogle: true });
    await page.goto('/?area=game-install&gameId=g1');

    await page.getByText('Other ways to install').click();
    await page.getByRole('button', { name: 'Install without Google' }).click();
    await expect(page.getByText('The selected files do not belong together.')).toBeVisible();

    const details = page.locator('.game-install-result__details').first();
    await details.locator('summary').click();
    const text = details.getByText(LONG_FAILURE_DETAILS);
    await expect(text).toBeVisible();
    const fits = await text.evaluate((el) => el.scrollWidth <= el.clientWidth && getComputedStyle(el).whiteSpace === 'normal');
    expect(fits).toBe(true);
  });

  test('Advanced is closed, and it lists the package files and the saved sources', async ({ page }) => {
    await mockGameInstallApi(page);
    await page.goto('/?area=game-install&gameId=g1');

    const advanced = page.locator('details.game-install-advanced');
    await expect(advanced).not.toHaveAttribute('open', /.*/);
    await advanced.locator('summary').click();

    await expect(page.getByRole('checkbox', { name: /alpha-7\.0\.159\.apkm/ })).toBeVisible();
    await expect(page.getByRole('combobox', { name: 'Source' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Delete Own mirror with a long name for the phone' })).toBeVisible();
  });
});
