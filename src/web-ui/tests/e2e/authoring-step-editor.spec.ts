import { expect, test, Locator, Page } from '@playwright/test';
import { mockAuthoringApi, stepEditorCommand, stepEditorSequence } from './helpers/authoringMock';

/**
 * Feature 208: the step rows, the blocks, and the step side panel of the Sequences page and the command form. A jsdom
 * test cannot measure layout, so this test runs in a real browser. All API routes are mocked. A tolerance of 1 px applies.
 */
const near = (actual: number, expected: number, tolerance = 1) =>
  expect(Math.abs(actual - expected)).toBeLessThanOrEqual(tolerance);

const openSequence = async (page: Page, viewport = { width: 1280, height: 800 }) => {
  await page.setViewportSize(viewport);
  const state = await mockAuthoringApi(page);
  state.sequences.push(stepEditorSequence());
  await page.goto('/');
  await page.getByRole('tab', { name: 'Authoring' }).click();
  await page.getByRole('tab', { name: 'Sequences' }).click();
  await page.getByTestId('sequence-row-s4').click();
  await expect(page.getByRole('button', { name: 'Back' })).toBeVisible();
  await expect(page.locator('.step-row')).toHaveCount(8);
  return state;
};

const openCommand = async (page: Page, viewport = { width: 1280, height: 800 }) => {
  await page.setViewportSize(viewport);
  const state = await mockAuthoringApi(page);
  state.commands.push(stepEditorCommand());
  await page.goto('/');
  await page.getByRole('tab', { name: 'Authoring' }).click();
  await page.getByRole('tab', { name: 'Commands' }).click();
  await page.getByTestId('command-row-c4').click();
  await expect(page.getByRole('button', { name: 'Back' })).toBeVisible();
  await expect(page.locator('.step-row')).toHaveCount(2);
  return state;
};

/** Opens the "more" menu of a row. The menu closes on a scroll, so the row is in view before the click. */
const openMenu = async (row: Locator) => {
  const more = row.getByRole('button', { name: /^More actions for / });
  await more.scrollIntoViewIfNeeded();
  await more.click();
};

const titles = (page: Page) => page.locator('.step-row .step-row__title');
const waitRow = (page: Page) => page.locator('.step-row', { hasText: 'Wait for image: toast' });
const noSidewaysScroll = async (page: Page) => {
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  expect(overflow).toBeLessThanOrEqual(0);
};

test.describe('Sequence step rows and blocks (desktop)', () => {
  test('E-01: each row is 56 px with a handle, a number, a 28 px icon box, a title, and three buttons', async ({ page }) => {
    await openSequence(page);
    const rows = page.locator('.step-row');
    for (let i = 0; i < 8; i += 1) {
      const row = rows.nth(i);
      near((await row.boundingBox())!.height, 56);
      await expect(row.locator('.step-row__handle')).toHaveCount(1);
      await expect(row.locator('.step-row__number')).toHaveCount(1);
      await expect(row.locator('.step-row__title')).toHaveCount(1);
      const icon = (await row.locator('.step-row__icon').boundingBox())!;
      near(icon.width, 28);
      near(icon.height, 28);
      // The only buttons are Edit, Duplicate, and More actions.
      await expect(row.locator('button')).toHaveCount(3);
      await expect(row.getByRole('button', { name: /^Edit / })).toHaveCount(1);
      await expect(row.getByRole('button', { name: /^Duplicate / })).toHaveCount(1);
      await expect(row.getByRole('button', { name: /^More actions for / })).toHaveCount(1);
    }
  });

  test('E-02: the numbers are 1, 2, 3, 3.1, 3.2, 4, 4.1, 4.2 (else children continue the count)', async ({ page }) => {
    await openSequence(page);
    await expect(page.locator('.step-row .step-row__number')).toHaveText(['1', '2', '3', '3.1', '3.2', '4', '4.1', '4.2']);
    await expect(titles(page)).toHaveText([
      'Open shop', 'Wait for image: toast', 'Repeat 3 times', 'Close shop', 'Collect reward', 'If image popup is visible', 'Open shop', 'Close shop',
    ]);
  });

  test('E-03: a loop block has a 4 px left border and the children start 28 px to the right', async ({ page }) => {
    await openSequence(page);
    const loop = page.getByTestId('loop-block');
    const border = await loop.evaluate((el) => {
      const style = getComputedStyle(el);
      return { width: style.borderLeftWidth, color: style.borderLeftColor };
    });
    expect(border.width).toBe('4px');
    expect(border.color).toBe('rgb(124, 58, 237)');

    const header = (await loop.locator('> .step-row').boundingBox())!;
    const child = (await loop.locator('.step-block__children .step-row').first().boundingBox())!;
    near(child.x - header.x, 28);

    const ifBlock = page.getByTestId('if-block');
    const ifBorder = await ifBlock.evaluate((el) => {
      const style = getComputedStyle(el);
      return { width: style.borderLeftWidth, color: style.borderLeftColor };
    });
    expect(ifBorder.width).toBe('4px');
    expect(ifBorder.color).toBe('rgb(8, 145, 178)');
  });

  test('E-04: the last row of a loop block is "Add step to loop" with three buttons', async ({ page }) => {
    await openSequence(page);
    const last = page.getByTestId('loop-block').locator('> .step-block__children > :last-child');
    await expect(last).toHaveClass(/step-block__add/);
    await expect(last).toContainText('Add step to loop');
    await expect(last.getByRole('button')).toHaveText(['Add step', 'Add break', 'Add if']);
    near((await last.boundingBox())!.height, 40, 2);
  });

  test('E-05, E-06, E-13: Edit opens the 480 px panel, Apply changes the row, and Cancel keeps it', async ({ page }) => {
    await openSequence(page);
    const row = waitRow(page);
    await row.getByRole('button', { name: /^Edit / }).click();

    const panel = page.getByRole('dialog', { name: 'Edit step' });
    await expect(panel).toBeVisible();
    const box = (await panel.boundingBox())!;
    near(box.width, 480);
    near(box.x + box.width, 1280);
    await expect(panel.getByRole('button').filter({ hasText: /^(Cancel|Apply)$/ })).toHaveText(['Cancel', 'Apply']);
    await expect(row).toHaveClass(/step-row--selected/);
    // The row stays visible on the left of the panel.
    const rowBox = (await row.boundingBox())!;
    expect(rowBox.x + rowBox.width).toBeLessThanOrEqual(box.x + 1);
    await expect(row.locator('.step-row__title')).toBeVisible();

    // E-13: the hint shows while the draft differs.
    const hint = page.getByText('The open step has changes that are not applied.');
    await expect(hint).toHaveCount(0);
    await panel.getByLabel('Wait timeout (ms)').fill('3500');
    await expect(hint).toBeVisible();

    // E-06: Cancel keeps the row.
    await panel.getByRole('button', { name: 'Cancel' }).click();
    await expect(panel).toHaveCount(0);
    await expect(row.locator('.step-row__detail')).toHaveText('timeout 2000 ms');

    // E-06: Apply changes the row.
    await row.getByRole('button', { name: /^Edit / }).click();
    await page.getByRole('dialog', { name: 'Edit step' }).getByLabel('Wait timeout (ms)').fill('3500');
    await page.getByRole('dialog', { name: 'Edit step' }).getByRole('button', { name: 'Apply' }).click();
    await expect(page.getByRole('dialog', { name: 'Edit step' })).toHaveCount(0);
    await expect(row.locator('.step-row__detail')).toHaveText('timeout 3500 ms');
  });

  test('E-05: the loop and the if open as "Edit loop" and "Edit if"', async ({ page }) => {
    await openSequence(page);
    await page.locator('.step-row', { hasText: 'Repeat 3 times' }).getByRole('button', { name: /^Edit / }).click();
    await expect(page.getByRole('dialog', { name: 'Edit loop' })).toBeVisible();
    await page.getByRole('dialog', { name: 'Edit loop' }).getByTestId('loop-count-input').fill('6');
    await page.getByRole('dialog', { name: 'Edit loop' }).getByRole('button', { name: 'Apply' }).click();
    await expect(page.locator('.step-row', { hasText: 'Repeat 6 times' })).toContainText('2 steps');
    await expect(page.locator('.step-row .step-row__number')).toHaveText(['1', '2', '3', '3.1', '3.2', '4', '4.1', '4.2']);
  });

  test('E-07: Edit on another row with a changed draft asks "Drop the changes to this step?"', async ({ page }) => {
    await openSequence(page);
    await waitRow(page).getByRole('button', { name: /^Edit / }).click();
    await page.getByRole('dialog', { name: 'Edit step' }).getByLabel('Wait timeout (ms)').fill('4000');
    await page.locator('.step-row').first().getByRole('button', { name: /^Edit / }).click();
    const dialog = page.getByRole('dialog', { name: 'Drop the changes to this step?' });
    await expect(dialog).toBeVisible();
    await dialog.getByRole('button', { name: 'Drop changes' }).click();
    await expect(page.locator('.step-row').first()).toHaveClass(/step-row--selected/);
    await expect(waitRow(page).locator('.step-row__detail')).toHaveText('timeout 2000 ms');
  });

  test('E-08: Move up is off for the first step and Move down moves it to place 2', async ({ page }) => {
    await openSequence(page);
    const first = page.locator('.step-row').first();
    await openMenu(first);
    await expect(page.getByRole('menuitem', { name: 'Move up' })).toHaveAttribute('aria-disabled', 'true');
    await page.getByRole('menuitem', { name: 'Move down' }).click();
    await expect(titles(page).nth(0)).toHaveText('Wait for image: toast');
    await expect(titles(page).nth(1)).toHaveText('Open shop');
  });

  test('E-09: Duplicate adds one more row with the same title after the step', async ({ page }) => {
    await openSequence(page);
    await waitRow(page).getByRole('button', { name: /^Duplicate / }).click();
    await expect(page.locator('.step-row')).toHaveCount(9);
    await expect(titles(page).nth(1)).toHaveText('Wait for image: toast');
    await expect(titles(page).nth(2)).toHaveText('Wait for image: toast');
  });

  test('E-10: Delete asks first and then removes the row', async ({ page }) => {
    await openSequence(page);
    await openMenu(waitRow(page));
    await page.getByRole('menuitem', { name: 'Delete' }).click();
    const dialog = page.getByRole('dialog', { name: 'Delete Wait for image: toast?' });
    await expect(dialog).toBeVisible();
    await dialog.getByRole('button', { name: 'Cancel' }).click();
    await expect(page.locator('.step-row')).toHaveCount(8);

    await openMenu(waitRow(page));
    await page.getByRole('menuitem', { name: 'Delete' }).click();
    await dialog.getByRole('button', { name: 'Delete' }).click();
    await expect(page.locator('.step-row')).toHaveCount(7);
    await expect(waitRow(page)).toHaveCount(0);
  });

  test('E-11: the menu of an if row has "Remove else"; a loop row has no else item', async ({ page }) => {
    await openSequence(page);
    await openMenu(page.locator('.step-row', { hasText: 'If image popup is visible' }));
    await expect(page.getByRole('menuitem', { name: 'Remove else' })).toBeVisible();
    await expect(page.getByRole('menuitem').last()).toHaveText(/Delete/);
    await page.keyboard.press('Escape');

    await openMenu(page.locator('.step-row', { hasText: 'Repeat 3 times' }));
    await expect(page.getByRole('menuitem', { name: /else/i })).toHaveCount(0);
  });

  test('E-14: at 1024 x 768 with the panel open, the edited row keeps its handle, number, icon, and title start visible', async ({ page }) => {
    await openSequence(page, { width: 1024, height: 768 });
    const row = waitRow(page);
    await row.getByRole('button', { name: /^Edit / }).click();
    const panel = page.getByRole('dialog', { name: 'Edit step' });
    await expect(panel).toBeVisible();
    const panelLeft = (await panel.boundingBox())!.x;
    for (const selector of ['.step-row__handle', '.step-row__number', '.step-row__icon']) {
      const box = (await row.locator(selector).boundingBox())!;
      expect(box.x + box.width).toBeLessThanOrEqual(panelLeft);
    }
    const title = (await row.locator('.step-row__title').boundingBox())!;
    expect(title.x + 40).toBeLessThanOrEqual(panelLeft);
    await noSidewaysScroll(page);
  });
});

test.describe('Command form step rows (desktop)', () => {
  test('E-12: rows as in a sequence, Edit opens the step panel, and Action type opens a new step', async ({ page }) => {
    await openCommand(page);
    const rows = page.locator('.step-row');
    for (let i = 0; i < 2; i += 1) {
      const row = rows.nth(i);
      near((await row.boundingBox())!.height, 56);
      await expect(row.locator('button')).toHaveCount(3);
      near((await row.locator('.step-row__icon').boundingBox())!.width, 28);
    }
    await expect(page.locator('.step-row .step-row__number')).toHaveText(['1', '2']);
    await expect(titles(page)).toHaveText(['Tap: img-a', 'Wait for image: img-b']);

    await rows.first().getByRole('button', { name: /^Edit / }).click();
    const panel = page.getByRole('dialog', { name: 'Edit step' });
    await expect(panel).toBeVisible();
    near((await panel.boundingBox())!.width, 480);
    await expect(rows.first()).toHaveClass(/step-row--selected/);
    await panel.getByRole('button', { name: 'Cancel' }).click();
    await expect(panel).toHaveCount(0);

    await page.getByLabel('Action type').selectOption('Swipe');
    await expect(page.getByRole('dialog', { name: 'New step' })).toBeVisible();
    await page.getByRole('dialog', { name: 'New step' }).getByRole('button', { name: 'Cancel' }).click();
    await expect(page.locator('.step-row')).toHaveCount(2);
  });

  test('E-12: Duplicate, Move, and Delete work in the command form', async ({ page }) => {
    await openCommand(page);
    await page.locator('.step-row').first().getByRole('button', { name: /^Duplicate / }).click();
    await expect(page.locator('.step-row')).toHaveCount(3);

    await openMenu(page.locator('.step-row').nth(2));
    await page.getByRole('menuitem', { name: 'Move up' }).click();
    await expect(titles(page).nth(1)).toHaveText('Wait for image: img-b');

    await openMenu(page.locator('.step-row').first());
    await page.getByRole('menuitem', { name: 'Delete' }).click();
    await page.getByRole('dialog', { name: 'Delete Tap: img-a?' }).getByRole('button', { name: 'Delete' }).click();
    await expect(page.locator('.step-row')).toHaveCount(2);
  });
});
