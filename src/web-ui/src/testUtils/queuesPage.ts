import { fireEvent, screen } from '@testing-library/react';

/** Opens the detail page of a queue from the list (feature 210). It waits for the heading of the page. */
export const openDetail = async (name = 'Daily'): Promise<void> => {
  await screen.findByText(name);
  fireEvent.click(screen.getByText(name));
  await screen.findByRole('heading', { name, level: 2 });
};

/** Opens the settings page of a queue from the list: the detail page first, then the button "Settings". */
export const openSettings = async (name = 'Daily'): Promise<void> => {
  await openDetail(name);
  fireEvent.click(screen.getByRole('button', { name: 'Settings' }));
  await screen.findByRole('heading', { name: `Settings · ${name}`, level: 2 });
};

/** Opens the entry side panel of an entry with the Edit button of its row. */
export const openEntryPanel = (entryName: string): void => {
  fireEvent.click(screen.getByRole('button', { name: `Edit ${entryName}` }));
};

/** Removes an entry with the row menu and the confirmation dialog. */
export const removeEntry = (entryName: string): void => {
  fireEvent.click(screen.getByRole('button', { name: `More actions for ${entryName}` }));
  fireEvent.click(screen.getByRole('menuitem', { name: 'Remove' }));
  fireEvent.click(screen.getByRole('button', { name: 'Remove' }));
};
