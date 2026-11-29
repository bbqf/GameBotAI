import { expect, test, Locator, Page } from '@playwright/test';
import { mockAuthoringApi, stepEditorCommand, stepPanelFieldsSequence } from './helpers/authoringMock';

/**
 * Feature 211: the fields of the step side panels (Edit if, Edit loop, Edit break, Edit step). A jsdom test cannot
 * measure layout, so this test runs in a real browser at 1280 px. All API routes are mocked. A tolerance of 1 px applies.
 */
const near = (actual: number, expected: number, tolerance = 1) =>
  expect(Math.abs(actual - expected)).toBeLessThanOrEqual(tolerance);

const RAW_VALUES = [
  'imageVisible', 'commandOutcome', 'commandStepOutcome', 'matchedImage', 'parameter',
  'success', 'executed', 'equals', 'notEquals', 'greaterThan', 'lessThan',
  'skipped_detection_failed', 'completed_timeout', 'image_detected',
];

const openSequence = async (page: Page) => {
  await page.setViewportSize({ width: 1280, height: 800 });
  const state = await mockAuthoringApi(page);
  state.sequences.push(stepPanelFieldsSequence());
  state.imageIds = ['popup', 'toast'];
  await page.goto('/');
  await page.getByRole('tab', { name: 'Authoring' }).click();
  await page.getByRole('tab', { name: 'Sequences' }).click();
  await page.getByTestId('sequence-row-s5').click();
  await expect(page.getByRole('button', { name: 'Back' })).toBeVisible();
  await expect(page.locator('.step-row')).toHaveCount(9);
  return state;
};

const editRow = async (page: Page, index: number, dialogName: string): Promise<Locator> => {
  await page.locator('.step-row').nth(index).getByRole('button', { name: /^Edit / }).click();
  const panel = page.getByRole('dialog', { name: dialogName });
  await expect(panel).toBeVisible();
  return panel;
};

/** The label sits above its control: the label bottom is not below the control top. */
const expectLabelAbove = async (panel: Locator, label: string) => {
  const text = panel.getByText(label, { exact: true }).first();
  const control = panel.getByLabel(label, { exact: true }).first();
  const labelBox = (await text.boundingBox())!;
  const controlBox = (await control.boundingBox())!;
  expect(labelBox.y + labelBox.height).toBeLessThanOrEqual(controlBox.y + 1);
};

const expectNoRawValues = async (panel: Locator) => {
  const texts = await panel.locator('option, [role="radio"]').allTextContents();
  for (const text of texts) {
    expect(RAW_VALUES).not.toContain(text.trim());
  }
};

test.describe('Step panel fields (desktop)', () => {
  test('E-01: Edit if has labels above the controls, readable texts, and a NOT switch with help', async ({ page }) => {
    await openSequence(page);
    const panel = await editRow(page, 2, 'Edit if');
    await expect(panel.getByRole('heading', { name: 'Condition' })).toBeVisible();
    await expect(panel.getByTestId('if-type-badge')).toHaveCount(0);
    for (const label of ['Condition', 'Image', 'Minimum similarity']) {
      await expectLabelAbove(panel, label);
    }
    await expect(panel.getByLabel('Condition', { exact: true })).toHaveValue('imageVisible');
    await expect(panel.getByLabel('Condition', { exact: true }).locator('option')).toHaveText([
      'Image shows', 'Result of a step', 'Result of a command step', 'Image that matched', 'Parameter value',
    ]);
    await expect(panel.getByRole('switch', { name: 'Invert the condition (NOT)' })).toBeVisible();
    await expect(panel.getByText('The block runs when the condition is false.')).toBeVisible();
    await expectNoRawValues(panel);

    // "Minimum similarity" is full width.
    const similarity = (await panel.getByLabel('Minimum similarity', { exact: true }).boundingBox())!;
    expect(similarity.width).toBeGreaterThanOrEqual(400);
    await expect(panel.getByLabel('Minimum similarity', { exact: true })).toHaveAttribute('placeholder', '0.85');
    await expect(panel.getByText('A value from 0 to 1. Empty means 0.85.')).toBeVisible();
  });

  test('E-02: the step select lists the earlier steps and the result is a segmented control', async ({ page }) => {
    await openSequence(page);
    const panel = await editRow(page, 2, 'Edit if');
    await panel.getByLabel('Condition', { exact: true }).selectOption('commandOutcome');
    await expectLabelAbove(panel, 'Step');
    const step = panel.getByLabel('Step', { exact: true });
    await expect(step.locator('option')).toHaveText(['Select a step', 'Step 1 · Open shop', 'Step 2 · Close shop']);
    await step.selectOption('step-2');
    const group = panel.getByRole('radiogroup', { name: 'Expected result' });
    await expect(group.getByRole('radio')).toHaveText(['Success', 'Failed', 'Skipped']);
    await group.getByRole('radio', { name: 'Failed' }).click();
    await expect(group.getByRole('radio', { name: 'Failed' })).toHaveAttribute('aria-checked', 'true');
    await panel.getByRole('switch', { name: 'Invert the condition (NOT)' }).click();
    await panel.getByRole('button', { name: 'Apply' }).click();
    await expect(page.locator('.step-row').nth(2).locator('.step-row__title')).toHaveText('If step step-2 is not failed');
  });

  test('E-03: "Result of a command step" shows Step and Command step side by side', async ({ page }) => {
    await openSequence(page);
    const panel = await editRow(page, 2, 'Edit if');
    await panel.getByLabel('Condition', { exact: true }).selectOption('commandStepOutcome');
    const step = (await panel.getByLabel('Step', { exact: true }).boundingBox())!;
    const order = (await panel.getByLabel('Command step', { exact: true }).boundingBox())!;
    near(step.y, order.y, 2);
    expect(order.x).toBeGreaterThan(step.x + step.width - 1);
    const group = panel.getByRole('radiogroup', { name: 'Expected result' });
    await expect(group.getByRole('radio')).toHaveText(['Ran', 'Not found', 'Timed out', 'Found']);
    await expectNoRawValues(panel);
  });

  test('E-04: the image field looks like a select, 40 px high, with the text on the left', async ({ page }) => {
    await openSequence(page);
    const panel = await editRow(page, 2, 'Edit if');
    const trigger = panel.getByTestId('if-condition-imageId');
    near((await trigger.boundingBox())!.height, 40);
    const box = (await trigger.boundingBox())!;
    const name = trigger.locator('span').last();
    const nameBox = (await name.boundingBox())!;
    expect(nameBox.x - box.x).toBeLessThan(60);
    await expect(trigger).toHaveCSS('font-weight', '400');
    await expect(trigger).toHaveCSS('justify-content', 'flex-start');

    // Open, select, and the value shows.
    await trigger.click();
    await page.getByTestId('image-selector-option').filter({ hasText: 'toast' }).click();
    await expect(trigger).toContainText('toast');
  });

  test('E-05: Edit loop (count) has "Repeat count" and Edit loop (while) has Condition, Limit, and the switch', async ({ page }) => {
    await openSequence(page);
    let panel = await editRow(page, 4, 'Edit loop');
    await expectLabelAbove(panel, 'Repeat count');
    await expect(panel.getByText('The loop runs its steps this number of times.')).toBeVisible();
    await panel.getByLabel('Repeat count', { exact: true }).fill('6');
    await panel.getByRole('button', { name: 'Apply' }).click();
    await expect(page.locator('.step-row').nth(4).locator('.step-row__title')).toHaveText('Repeat 6 times');

    panel = await editRow(page, 6, 'Edit loop');
    await expect(panel.getByRole('heading', { name: 'Condition' })).toBeVisible();
    await expect(panel.getByRole('heading', { name: 'Limit' })).toBeVisible();
    await expectLabelAbove(panel, 'Maximum repeats');
    await expect(panel.getByLabel('Maximum repeats', { exact: true })).toHaveValue('5');
    await expect(panel.getByLabel('Maximum repeats', { exact: true })).toHaveAttribute('placeholder', 'No maximum');
    await expect(panel.getByText('The loop runs while the condition is false.')).toBeVisible();
    const sw = panel.getByRole('switch', { name: 'Continue at the maximum' });
    await expect(sw).toHaveAttribute('aria-checked', 'false');
    await sw.click();
    await expect(sw).toHaveAttribute('aria-checked', 'true');
    await expect(panel.getByText(/Max:|Give up at Max/)).toHaveCount(0);
    await panel.getByLabel('Maximum repeats', { exact: true }).fill('9');
    await panel.getByRole('button', { name: 'Apply' }).click();
    await expect(page.locator('.step-row').nth(6).locator('.step-row__detail')).toContainText('max. 9 iterations');
  });

  test('E-06: Edit break has "Stop the loop" and the shared condition fields', async ({ page }) => {
    await openSequence(page);
    const panel = await editRow(page, 8, 'Edit break');
    const group = panel.getByRole('radiogroup', { name: 'Stop the loop' });
    await expect(group.getByRole('radio')).toHaveText(['Always', 'When a condition is true']);
    await expect(group.getByRole('radio', { name: 'When a condition is true' })).toHaveAttribute('aria-checked', 'true');
    await expect(panel.getByLabel('Condition', { exact: true }).locator('option')).toHaveText([
      'Image shows', 'Result of a step', 'Result of a command step',
    ]);
    // The Step select lists the steps before the break, with the loop block.
    await expect(panel.getByLabel('Step', { exact: true }).locator('option')).toHaveText([
      'Select a step',
      'Step 1 · Open shop',
      'Step 2 · Close shop',
      'Step 3 · If image popup is visible',
      'Step 3.1 · Open shop',
      'Step 4 · Repeat 3 times',
      'Step 4.1 · Close shop',
      'Step 5 · Repeat while image popup is visible',
      'Step 5.1 · Collect reward',
    ]);
    await expect(panel.getByText('Break', { exact: true })).toHaveCount(0);
    await group.getByRole('radio', { name: 'Always' }).click();
    await expect(panel.getByLabel('Condition', { exact: true })).toHaveCount(0);
    await panel.getByRole('button', { name: 'Apply' }).click();
    await expect(page.locator('.step-row').nth(8).locator('.step-row__detail')).toHaveText('Always');
  });

  test('E-07: Edit step shows the condition fields with readable texts and the result segments', async ({ page }) => {
    await openSequence(page);
    const panel = await editRow(page, 1, 'Edit step');
    await expectLabelAbove(panel, 'Condition');
    await expect(panel.getByLabel('Condition', { exact: true }).locator('option').first()).toHaveText('None');
    await expect(panel.getByLabel('Condition', { exact: true })).toHaveValue('commandStepOutcome');
    await expect(panel.getByRole('switch', { name: 'Invert the condition (NOT)' })).toHaveAttribute('aria-checked', 'true');
    await expect(panel.getByText('The step runs when the condition is false.')).toBeVisible();
    await expect(panel.getByLabel('Step', { exact: true }).locator('option')).toHaveText(['Select a step', 'Step 1 · Open shop']);
    await expect(panel.getByLabel('Command step', { exact: true })).toHaveValue('1');
    await expect(panel.getByRole('radio', { name: 'Ran' })).toHaveAttribute('aria-checked', 'true');
    await expectNoRawValues(panel);
    await panel.getByRole('radio', { name: 'Found', exact: true }).click();
    await panel.getByRole('button', { name: 'Apply' }).click();
    await expect(page.locator('.step-row').nth(1).locator('.step-row__detail')).toHaveText('If command step 1 is not found');
  });

  test('E-08: the image field of the command form step panel is also 40 px high', async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 });
    const state = await mockAuthoringApi(page);
    state.commands.push(stepEditorCommand());
    await page.goto('/');
    await page.getByRole('tab', { name: 'Authoring' }).click();
    await page.getByRole('tab', { name: 'Commands' }).click();
    await page.getByTestId('command-row-c4').click();
    await expect(page.locator('.step-row')).toHaveCount(2);
    await page.locator('.step-row').first().getByRole('button', { name: /^Edit / }).click();
    const trigger = page.getByRole('dialog', { name: 'Edit step' }).locator('.image-selector__trigger').first();
    near((await trigger.boundingBox())!.height, 40);
    await expect(trigger).toHaveCSS('font-weight', '400');
  });
});
