import { fireEvent, screen, within } from '@testing-library/react';

/** The side panel of one step (feature 208). */
export const stepEditorPanel = (): HTMLElement => screen.getByTestId('step-editor-panel');

/** Selects "Edit <title>" on a step row. The title is the exact row title, or a pattern. */
export const openStepEditor = (title: string | RegExp): void => {
  const name = typeof title === 'string' ? `Edit ${title}` : title;
  fireEvent.click(screen.getByRole('button', { name }));
};

/** Selects Apply in the step panel. */
export const applyStepEditor = (): void => {
  fireEvent.click(within(stepEditorPanel()).getByRole('button', { name: 'Apply' }));
};

/** Selects Cancel in the step panel. */
export const cancelStepEditor = (): void => {
  fireEvent.click(within(stepEditorPanel()).getByRole('button', { name: 'Cancel' }));
};

/** Opens the panel of the first Edit button of a row that has this title, as a pattern. */
export const openFirstStepEditor = (): void => {
  fireEvent.click(screen.getAllByRole('button', { name: /^Edit / })[0]);
};

/** Opens "More actions for <title>" and selects an item of the menu, for example "Delete". */
export const chooseStepMenuItem = (title: string | RegExp, item: string): void => {
  const name = typeof title === 'string' ? `More actions for ${title}` : title;
  fireEvent.click(screen.getByRole('button', { name }));
  fireEvent.click(screen.getByRole('menuitem', { name: item }));
};

/** The shared confirmation dialog that shows now. */
export const confirmDialogElement = (): HTMLElement => {
  const dialog = document.querySelector<HTMLElement>('.ui-dialog');
  if (!dialog) throw new Error('No confirmation dialog shows.');
  return dialog;
};

/** Selects a button of the confirmation dialog, by default the confirm button "Delete". */
export const answerStepDialog = (buttonName = 'Delete'): void => {
  fireEvent.click(within(confirmDialogElement()).getByRole('button', { name: buttonName }));
};

/** Deletes a step: "⋮" > Delete, then the confirm button of the dialog. */
export const deleteStepRow = (title: string): void => {
  chooseStepMenuItem(title, 'Delete');
  answerStepDialog('Delete');
};
